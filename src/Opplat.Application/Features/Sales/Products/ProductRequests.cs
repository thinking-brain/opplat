using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Repositories.Sales;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Sales.Common;
using Opplat.Application.Features.Store;
using Opplat.Domain.Entities.Sales;
using Opplat.Domain.Entities.Store;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Sales.Products;

public sealed record ProductForSaleDto(
    Guid Id,
    string Name,
    string Code,
    string Description,
    decimal Price,
    decimal TaxRate,
    string? Barcode,
    Guid? InventoryProductId,
    bool Active,
    string? ImageUrl);

public sealed record ListProductsQuery() : IQuery<IReadOnlyList<ProductForSaleDto>>;

public sealed class ListProductsQueryHandler(OpplatDbContext db, IStoreImageStorage images)
    : IQueryHandler<ListProductsQuery, IReadOnlyList<ProductForSaleDto>>
{
    public async Task<IReadOnlyList<ProductForSaleDto>> Handle(ListProductsQuery request, CancellationToken cancellationToken)
    {
        var products = await db.ProductsForSale.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var keys = await db.StoreProductImages.AsNoTracking()
            .Join(db.StoreProducts, i => i.StoreProductId, s => s.Id, (i, s) => new { s.ProductForSaleId, i.StorageKey, i.SortOrder })
            .ToListAsync(cancellationToken);
        var firstImage = keys.GroupBy(k => k.ProductForSaleId)
            .ToDictionary(g => g.Key, g => g.OrderBy(k => k.SortOrder).First().StorageKey);

        return products.Select(p => new ProductForSaleDto(
            p.Id, p.Name, p.Code, p.Description, p.Price, p.TaxRate, p.Barcode, p.InventoryProductId, p.Active,
            firstImage.TryGetValue(p.Id, out var key) ? images.GetPublicUrl(key) : null)).ToList();
    }
}

public sealed record UploadProductImageCommand(Guid ProductId, byte[] Content, string ContentType, string? User)
    : ICommand<SalesCommandResult>;

/// <summary>Keeps a single picture per product; it reuses the store image tables so the online store shows it too.</summary>
public sealed class UploadProductImageCommandHandler(
    OpplatDbContext db,
    StoreAccess access,
    IStoreImageStorage images,
    IOptions<OnlineStoreOptions> options) : ICommandHandler<UploadProductImageCommand, SalesCommandResult>
{
    public async Task<SalesCommandResult> Handle(UploadProductImageCommand request, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenantIdentifier)
        {
            return SalesCommandResult.From(false, "Tenant could not be resolved.");
        }

        if (request.Content.Length == 0 || request.Content.Length > options.Value.MaxImageBytes)
        {
            return SalesCommandResult.From(false, $"The image must be smaller than {options.Value.MaxImageBytes / (1024 * 1024)} MB.");
        }

        if (!ImageSignature.Matches(request.Content, request.ContentType))
        {
            return SalesCommandResult.From(false, "Only JPEG, PNG and WebP images are supported.");
        }

        if (!await db.ProductsForSale.AnyAsync(p => p.Id == request.ProductId, cancellationToken))
        {
            return SalesCommandResult.From(false, "Product not found.");
        }

        var now = DateTime.UtcNow;
        var store = await db.StoreProducts.Include(s => s.Images)
            .FirstOrDefaultAsync(s => s.ProductForSaleId == request.ProductId, cancellationToken);
        if (store is null)
        {
            store = new StoreProduct { Id = Guid.NewGuid(), ProductForSaleId = request.ProductId, CreatedAt = now, CreatedBy = request.User };
            db.StoreProducts.Add(store);
        }

        string key;
        await using (var stream = new MemoryStream(request.Content))
        {
            key = await images.SaveAsync(tenantIdentifier, stream, request.ContentType, cancellationToken);
        }

        var previousKeys = store.Images.Select(i => i.StorageKey).ToList();
        db.StoreProductImages.RemoveRange(store.Images);
        db.StoreProductImages.Add(new StoreProductImage
        {
            Id = Guid.NewGuid(),
            StoreProductId = store.Id,
            StorageKey = key,
            ContentType = request.ContentType,
            SizeBytes = request.Content.Length,
            SortOrder = 0,
            CreatedAt = now,
            ModifiedAt = now,
            CreatedBy = request.User
        });
        store.ModifiedAt = now;
        store.ModifiedBy = request.User;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await images.DeleteAsync(key, cancellationToken);
            throw;
        }

        foreach (var previous in previousKeys)
        {
            await images.DeleteAsync(previous, cancellationToken);
        }

        return SalesCommandResult.From(true, "Image uploaded successfully.");
    }
}

/// <summary>Product payload from the UI; null members are left unchanged on update and defaulted on create.</summary>
public sealed record ProductForSaleInput(
    Guid? Id,
    string? Name,
    string? Code,
    string? Description,
    decimal? Price,
    decimal? TaxRate,
    string? Barcode,
    Guid? InventoryProductId,
    bool? Active);

public sealed record CreateProductCommand(ProductForSaleInput Product, string? User) : ICommand<SalesCommandResult>;

public sealed class CreateProductCommandHandler(IProductRepository repository)
    : ICommandHandler<CreateProductCommand, SalesCommandResult>
{
    public async Task<SalesCommandResult> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        var input = request.Product;
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return SalesCommandResult.From(false, "Product name is required.");
        }

        if (input.Price is < 0 || input.TaxRate is < 0 or > 100)
        {
            return SalesCommandResult.From(false, "Price or tax rate is out of range.");
        }

        var barcode = string.IsNullOrWhiteSpace(input.Barcode) ? null : input.Barcode.Trim();
        var product = new ProductForSale
        {
            Name = input.Name.Trim(),
            Code = string.IsNullOrWhiteSpace(input.Code)
                ? barcode ?? Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()
                : input.Code.Trim(),
            Description = input.Description ?? string.Empty,
            Price = input.Price ?? 0m,
            TaxRate = input.TaxRate ?? 21m,
            Barcode = barcode,
            InventoryProductId = input.InventoryProductId,
            Active = input.Active ?? true,
            CreatedBy = request.User,
            ModifiedBy = request.User,
        };

        var response = await repository.Create(product);
        return SalesCommandResult.From(response.IsOk, response.Message);
    }
}

public sealed record UpdateProductCommand(ProductForSaleInput Product, string? User) : ICommand<SalesCommandResult>;

public sealed class UpdateProductCommandHandler(IProductRepository repository)
    : ICommandHandler<UpdateProductCommand, SalesCommandResult>
{
    public async Task<SalesCommandResult> Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        var input = request.Product;
        if (input.Id is not { } id || id == Guid.Empty)
        {
            return SalesCommandResult.From(false, "Product id is required.");
        }

        var product = await repository.Find(id);
        if (product is null)
        {
            return SalesCommandResult.From(false, "Product not found.");
        }

        if (input.Name is not null)
        {
            if (string.IsNullOrWhiteSpace(input.Name))
            {
                return SalesCommandResult.From(false, "Product name is required.");
            }

            product.Name = input.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(input.Code)) product.Code = input.Code.Trim();
        if (input.Description is not null) product.Description = input.Description;
        if (input.Price is { } price) product.Price = price;
        if (input.TaxRate is { } taxRate) product.TaxRate = taxRate;
        if (input.Barcode is not null) product.Barcode = string.IsNullOrWhiteSpace(input.Barcode) ? null : input.Barcode.Trim();
        if (input.InventoryProductId is { } inventoryProductId) product.InventoryProductId = inventoryProductId;
        if (input.Active is { } active) product.Active = active;
        product.ModifiedBy = request.User;

        var response = await repository.Update(product);
        return SalesCommandResult.From(response.IsOk, response.Message);
    }
}

public sealed record DeleteProductCommand(string Id, string? User) : ICommand<SalesCommandResult>;

public sealed class DeleteProductCommandHandler(IProductRepository repository)
    : ICommandHandler<DeleteProductCommand, SalesCommandResult>
{
    public async Task<SalesCommandResult> Handle(DeleteProductCommand request, CancellationToken cancellationToken)
    {
        var response = await repository.Delete(Guid.Parse(request.Id));
        return SalesCommandResult.From(response.IsOk, response.Message);
    }
}


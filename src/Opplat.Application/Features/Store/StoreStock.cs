using System.Data;
using Microsoft.EntityFrameworkCore;
using Opplat.Domain.Entities.Inventory;
using Opplat.Domain.Entities.Store;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Store;

/// <summary>Stock rules of the online store: available = on hand minus live reservations.</summary>
internal static class StoreStock
{
    /// <summary>Runs <paramref name="action"/> under a per-tenant stock lock so two checkouts cannot sell the last unit twice.</summary>
    public static async Task<T> WithStockLockAsync<T>(OpplatDbContext db, string tenantKey, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        var relational = db.Database.IsRelational();
        var ownsTransaction = relational && db.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;

        try
        {
            if (relational && db.Database.ProviderName!.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock(hashtext({0}))", [$"store-stock:{tenantKey}"], cancellationToken);
            }

            var result = await action();
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    /// <summary>Units that can still be sold for each inventory product (never negative).</summary>
    public static async Task<Dictionary<Guid, decimal>> AvailableAsync(
        OpplatDbContext db,
        IReadOnlyCollection<Guid> inventoryProductIds,
        Guid? storageId,
        DateTime now,
        Guid? excludeOrderId,
        CancellationToken cancellationToken)
    {
        if (inventoryProductIds.Count == 0)
        {
            return [];
        }

        var onHandQuery = db.Inventories.Where(i => inventoryProductIds.Contains(i.ProductId));
        if (storageId is { } storage)
        {
            onHandQuery = onHandQuery.Where(i => i.StorageId == storage);
        }

        var onHand = (await onHandQuery.Select(i => new { i.ProductId, i.Quantity }).ToListAsync(cancellationToken))
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var reserved = (await db.StockReservations
                .Where(r => inventoryProductIds.Contains(r.InventoryProductId)
                    && r.Status == StockReservationStatus.Active
                    && r.ExpiresAt > now
                    && (excludeOrderId == null || r.OnlineOrderId != excludeOrderId))
                .Select(r => new { r.InventoryProductId, r.Quantity })
                .ToListAsync(cancellationToken))
            .GroupBy(r => r.InventoryProductId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));

        return inventoryProductIds.ToDictionary(
            id => id,
            id => Math.Max(0m, onHand.GetValueOrDefault(id) - reserved.GetValueOrDefault(id)));
    }

    /// <summary>Removes stock, drawing from the warehouses holding the most units first.</summary>
    public static async Task TakeAsync(
        OpplatDbContext db, Guid inventoryProductId, decimal quantity, Guid? storageId, string note, string user, CancellationToken cancellationToken)
    {
        var query = db.Inventories.Where(i => i.ProductId == inventoryProductId && i.Quantity > 0);
        if (storageId is { } storage)
        {
            query = query.Where(i => i.StorageId == storage);
        }

        var rows = (await query.ToListAsync(cancellationToken)).OrderByDescending(i => i.Quantity).ToList();
        var remaining = quantity;
        foreach (var row in rows)
        {
            if (remaining <= 0)
            {
                break;
            }

            var taken = Math.Min(row.Quantity, remaining);
            row.Quantity -= taken;
            row.UpdatedOn = DateTime.UtcNow;
            row.User = user;
            remaining -= taken;
            db.ProductMovements.Add(new ProductMovement
            {
                Id = Guid.NewGuid(),
                Date = DateTime.UtcNow,
                ProductId = inventoryProductId,
                StorageId = row.StorageId,
                Quantity = taken,
                Type = MovementType.IndependentSale,
                Observations = note,
                User = user,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow
            });
        }

        if (remaining > 0)
        {
            throw new InvalidOperationException("Not enough stock to complete the order.");
        }
    }

    /// <summary>Puts back the stock a cancelled order took, into the same warehouses.</summary>
    public static async Task RestockAsync(OpplatDbContext db, string note, string user, CancellationToken cancellationToken)
    {
        var movements = await db.ProductMovements
            .Where(m => m.Observations == note && m.Type == MovementType.IndependentSale)
            .ToListAsync(cancellationToken);

        foreach (var movement in movements)
        {
            var row = await db.Inventories.FirstOrDefaultAsync(
                i => i.ProductId == movement.ProductId && i.StorageId == movement.StorageId, cancellationToken);
            if (row is null)
            {
                db.Inventories.Add(new ProductInventory
                {
                    ProductId = movement.ProductId,
                    StorageId = movement.StorageId,
                    Quantity = movement.Quantity,
                    UpdatedOn = DateTime.UtcNow,
                    User = user
                });
            }
            else
            {
                row.Quantity += movement.Quantity;
                row.UpdatedOn = DateTime.UtcNow;
                row.User = user;
            }

            db.ProductMovements.Add(new ProductMovement
            {
                Id = Guid.NewGuid(),
                Date = DateTime.UtcNow,
                ProductId = movement.ProductId,
                StorageId = movement.StorageId,
                Quantity = movement.Quantity,
                Type = MovementType.InputByAdjustment,
                Observations = $"Restock: {note}",
                User = user,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow
            });
        }
    }

    public static string OrderNote(Guid orderId) => $"Online order {orderId:N}";
}

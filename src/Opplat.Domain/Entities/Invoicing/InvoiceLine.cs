using System.Text.Json.Serialization;

namespace Opplat.Domain.Entities.Invoicing;

public sealed class InvoiceLine : BaseEntity
{
    public Guid InvoiceId { get; set; }

    [JsonIgnore]
    public Invoice? Invoice { get; set; }

    public Guid? ProductId { get; set; }

    public string Description { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal TaxRate { get; set; }

    public decimal LineTotal { get; set; }

    /// <summary>Line total including tax; 0 on rows created before POS tickets needed it.</summary>
    public decimal GrossTotal { get; set; }
}
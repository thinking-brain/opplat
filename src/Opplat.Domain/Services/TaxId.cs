namespace Opplat.Domain.Services;

public static class TaxId
{
    /// <summary>Removes spaces, dashes and dots and upper-cases, e.g. "b-12.345.678" → "B12345678".</summary>
    public static string Normalize(string? value)
        => string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.'))
            .ToUpperInvariant();
}

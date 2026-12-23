namespace Domain.Entities;

public sealed class DestekTalebi
{
    public string Id { get; set; } = string.Empty;
    public string? KullaniciId { get; set; }
    public string Konu { get; set; } = string.Empty;
    public string Mesaj { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Telefon { get; set; }
    public string? Ekran { get; set; }
    public string? IlgiliVarlikTuru { get; set; }
    public string? IlgiliVarlikId { get; set; }
    public string Durum { get; set; } = "ACIK";
    public string? YoneticiNotu { get; set; }
    public DateTime AlinmaTarihi { get; set; } = DateTime.UtcNow;
    public DateTime? GuncellemeTarihi { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public int Version { get; set; } = 1;
}

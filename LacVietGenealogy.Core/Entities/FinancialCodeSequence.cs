namespace LacVietGenealogy.Core.Entities;

/// <summary>Bộ đếm mã phiếu theo dòng họ / tiền tố / năm để mã không bao giờ bị dùng lại.</summary>
public class FinancialCodeSequence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public int Year { get; set; }
    public int LastNumber { get; set; }
}

using LacVietGenealogy.Core.Interfaces;

namespace LacVietGenealogy.API.Services;

public class CurrentFamilyTreeService : ICurrentFamilyTreeService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private Guid? _explicitFamilyTreeId;

    public CurrentFamilyTreeService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Dùng trong SignalR hub: HttpContext không đáng tin cậy ở mỗi lần gọi hub,
    /// nên hub tự đặt dòng họ lấy từ claim family_tree_id của chính kết nối.
    /// </summary>
    public void UseFamilyTree(Guid familyTreeId) => _explicitFamilyTreeId = familyTreeId;

    public Guid FamilyTreeId
    {
        get
        {
            if (_explicitFamilyTreeId.HasValue) return _explicitFamilyTreeId.Value;
            var claim = _httpContextAccessor.HttpContext?.User.FindFirst("family_tree_id");
            if (claim == null || !Guid.TryParse(claim.Value, out var id))
                throw new UnauthorizedAccessException("Thiếu hoặc không hợp lệ family_tree_id claim trong token.");
            return id;
        }
    }
}

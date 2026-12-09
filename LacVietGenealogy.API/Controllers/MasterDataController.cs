using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/master-data")]
[Authorize]
public class MasterDataController : ControllerBase
{
    private readonly AppDbContext _context;

    public MasterDataController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("options/{dataKey}")]
    public async Task<IActionResult> GetOptions(string dataKey)
    {
        var options = await _context.MasterData
            .Where(item => item.DataKey == dataKey && item.DeletedAt == null)
            .OrderBy(item => item.Id)
            .Select(item => new { item.Name, item.DataValue })
            .ToListAsync();
        return Ok(options);
    }
}

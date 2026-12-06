using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Netzwerk.DTOs;
using Netzwerk.Interfaces;
using Netzwerk.Model;

namespace Netzwerk.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MapController(IMapService maps) : ControllerBase
{
    /// <summary>Öffentliche und eigene Karten; <c>?mine=true</c> nur eigene.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<MapDto>>> GetMaps([FromQuery] bool mine = false) =>
        Ok(await maps.GetMapsAsync(mine));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MapDto>> GetMap(int id) => await maps.GetMapAsync(id);

    [HttpPost]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<MapDto>> PostMap(MapRequest request)
    {
        var map = await maps.CreateMapAsync(request);
        return CreatedAtAction(nameof(GetMap), new { id = map.Id }, map);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<MapDto>> PutMap(int id, MapRequest request) => await maps.UpdateMapAsync(id, request);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<IActionResult> DeleteMap(int id)
    {
        await maps.DeleteMapAsync(id);
        return NoContent();
    }
}

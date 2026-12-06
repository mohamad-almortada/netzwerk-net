using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Netzwerk.DTOs;
using Netzwerk.Interfaces;
using Netzwerk.Model;

namespace Netzwerk.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MarkerController(IMarkerService markers) : ControllerBase
{
    /// <summary>
    /// Sichtbare Marker, optional nach Kartenausschnitt (minLat/maxLat/minLon/maxLon), Kategorie, Status, Karte.
    /// Paginiert (page, pageSize ≤ 500); Gesamtzahl im Header <c>X-Total-Count</c>.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<MarkerDto>>> GetMarkers([FromQuery] MarkerQuery query)
    {
        var (items, total) = await markers.GetMarkersAsync(query);
        Response.Headers["X-Total-Count"] = total.ToString();
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MarkerDto>> GetMarker(int id) => await markers.GetMarkerAsync(id);

    [HttpPost]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<MarkerDto>> PostMarker(MarkerRequest request)
    {
        var marker = await markers.CreateMarkerAsync(request);
        return CreatedAtAction(nameof(GetMarker), new { id = marker.Id }, marker);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<MarkerDto>> PutMarker(int id, MarkerRequest request) =>
        await markers.UpdateMarkerAsync(id, request);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<IActionResult> DeleteMarker(int id)
    {
        await markers.DeleteMarkerAsync(id);
        return NoContent();
    }

    /// <summary>Admin-Entscheidung: verified / rejected / pending (Votes ändern sie danach nicht mehr).</summary>
    [HttpPut("{id:int}/status")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<MarkerDto>> PutStatus(int id, StatusRequest request) =>
        await markers.SetStatusAsync(id, request.Status);
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Netzwerk.DTOs;
using Netzwerk.Interfaces;
using Netzwerk.Model;

namespace Netzwerk.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Writers)]
public class VoteController(IVoteService votes) : ControllerBase
{
    /// <summary>Meine abgegebenen Stimmen.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<VoteDto>>> GetMyVotes() => Ok(await votes.GetMyVotesAsync());

    /// <summary>Stimme abgeben oder ändern (+1 / -1). Eigene Marker sind ausgenommen.</summary>
    [HttpPost]
    public async Task<ActionResult<VoteResultDto>> PostVote(VoteRequest request) => await votes.VoteAsync(request);

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<VoteResultDto>> DeleteVote(int id) => await votes.DeleteVoteAsync(id);
}

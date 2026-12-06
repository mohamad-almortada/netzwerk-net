using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;
using Netzwerk.Model;

namespace Netzwerk.Services;

public class VoteService(ApiContext db, ICurrentUser current, IConfiguration config) : IVoteService
{
    public async Task<IEnumerable<VoteDto>> GetMyVotesAsync()
    {
        var me = current.Id;
        if (me is null) return [];
        return await db.Votes.AsNoTracking().Where(v => v.UserId == me).Select(Mapping.VoteProjection).ToListAsync();
    }

    /// <summary>Legt die Stimme des Nutzers an oder ändert sie (eine Stimme je Nutzer und Marker).</summary>
    public async Task<VoteResultDto> VoteAsync(VoteRequest request)
    {
        var userId = current.Id ?? throw new ForbiddenException();
        if (request.VoteValue is not (1 or -1)) throw new BadRequestException("VoteValue muss 1 oder -1 sein.");

        var me = current.Id;
        var admin = current.IsAdmin;
        var marker = await db.Markers
                         .Where(m => admin || m.Map.IsPublic || m.Map.UserId == me)
                         .SingleOrDefaultAsync(m => m.Id == request.MarkerId)
                     ?? throw new NotFoundException("Marker nicht gefunden.");
        if (marker.UserId == userId) throw new ForbiddenException("Eigene Marker können nicht bewertet werden.");

        var vote = await db.Votes.SingleOrDefaultAsync(v => v.MarkerId == marker.Id && v.UserId == userId);
        if (vote is null)
        {
            vote = new Vote { MarkerId = marker.Id, UserId = userId, CreatedAt = DateTime.UtcNow };
            db.Votes.Add(vote);
        }

        vote.VoteValue = request.VoteValue;
        await db.SaveChangesAsync();

        var (score, status) = await RecalculateAsync(marker);
        return new VoteResultDto
        {
            Vote = new VoteDto { Id = vote.Id, MarkerId = vote.MarkerId, UserId = vote.UserId, VoteValue = vote.VoteValue },
            Score = score,
            MarkerStatus = status
        };
    }

    public async Task<VoteResultDto> DeleteVoteAsync(int voteId)
    {
        var vote = await db.Votes.SingleOrDefaultAsync(v => v.Id == voteId) ?? throw new NotFoundException();
        if (!current.CanModify(vote.UserId)) throw new ForbiddenException();

        var marker = await db.Markers.SingleAsync(m => m.Id == vote.MarkerId);
        db.Votes.Remove(vote);
        await db.SaveChangesAsync();

        var (score, status) = await RecalculateAsync(marker);
        return new VoteResultDto { Vote = new VoteDto { Id = voteId, MarkerId = marker.Id }, Score = score, MarkerStatus = status };
    }

    /// <summary>
    /// Status aus Stimmen: Score >= Schwelle -> verified, <= -Schwelle -> rejected, sonst pending.
    /// Admin-Entscheidungen (VerifiedBy gesetzt) bleiben unberührt.
    /// </summary>
    private async Task<(int Score, string Status)> RecalculateAsync(Marker marker)
    {
        var score = await db.Votes.Where(v => v.MarkerId == marker.Id).SumAsync(v => (int)v.VoteValue);
        if (marker.VerifiedBy is not null) return (score, marker.Status);

        var threshold = Math.Max(1, config.GetValue("Verification:Threshold", 3));
        var status = score >= threshold ? MarkerStatus.Verified
            : score <= -threshold ? MarkerStatus.Rejected
            : MarkerStatus.Pending;
        if (status != marker.Status)
        {
            marker.Status = status;
            marker.VerifiedAt = status == MarkerStatus.Pending ? null : DateTime.UtcNow;
            marker.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        return (score, status);
    }
}

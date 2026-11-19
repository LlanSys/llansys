using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Trials.Admin.TransitionTrial;

public sealed record TransitionTrialRequest(Guid TrialRequestId, uint Version, TrialStatus Next);

public sealed class TransitionTrial(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    /// <param name="actor">The signed-in staff member's name, taken from the server-side principal, never from the UI.</param>
    public async Task<AppResponse<TrialStatus>> HandleAsync(TransitionTrialRequest request, string actor, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var trial = await db.TrialRequests.SingleOrDefaultAsync(t => t.Id == request.TrialRequestId, cancellationToken);
        if (trial is null)
        {
            return AppResponses.Failure<TrialStatus>(new("trial.not_found", "This request no longer exists."));
        }

        db.Entry(trial).Property(t => t.Version).OriginalValue = request.Version;

        if (!trial.TransitionTo(request.Next, actor, clock.GetUtcNow()))
        {
            return AppResponses.Failure<TrialStatus>(new("trial.invalid_transition", $"A {trial.Status} request cannot move to {request.Next}."));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AppResponses.Failure<TrialStatus>(new("trial.conflict", "Someone else updated this request. The list has been refreshed."));
        }

        return AppResponses.Success(trial.Status, $"Moved to {trial.Status}.");
    }
}

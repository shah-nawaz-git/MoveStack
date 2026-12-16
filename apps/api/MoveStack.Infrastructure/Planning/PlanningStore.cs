using Microsoft.EntityFrameworkCore;
using MoveStack.Application.Ownership;
using MoveStack.Application.Planning;
using MoveStack.Domain.Entities;

namespace MoveStack.Infrastructure.Planning;

public sealed class PlanningStore(MoveStackDbContext database) : IPlanningStore
{
    public Task<Project?> FindProjectAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken) =>
        database.Projects
            .OwnedBy(owner)
            .Include(project => project.CargoSpace)
            .Include(project => project.ItemTypes)
            .SingleOrDefaultAsync(project => project.Id == projectId, cancellationToken);

    public Task<OptimizationJob?> FindJobAsync(OwnerKey owner, Guid jobId, CancellationToken cancellationToken) =>
        database.OptimizationJobs
            .Where(job => job.Id == jobId)
            .Where(job => database.Projects.OwnedBy(owner).Any(project => project.Id == job.ProjectId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<OptimizationJob?> FindReusableJobAsync(Guid projectId, string fingerprint, CancellationToken cancellationToken) =>
        database.OptimizationJobs
            .Where(job => job.ProjectId == projectId && job.Fingerprint == fingerprint)
            .Where(job => job.Status == JobStatus.Queued || job.Status == JobStatus.Running || job.Status == JobStatus.Succeeded)
            .OrderByDescending(job => job.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<OptimizationJob>> ListJobsAsync(OwnerKey owner, Guid projectId, int take, CancellationToken cancellationToken) =>
        await database.OptimizationJobs
            .Where(job => job.ProjectId == projectId)
            .Where(job => database.Projects.OwnedBy(owner).Any(project => project.Id == job.ProjectId))
            .OrderByDescending(job => job.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Plan>> ListPlansAsync(Guid jobId, CancellationToken cancellationToken) =>
        await database.Plans
            .Where(plan => plan.JobId == jobId)
            .OrderBy(plan => plan.CandidateIndex)
            .ToListAsync(cancellationToken);

    public async Task<OwnedPlan?> FindPlanAsync(OwnerKey owner, Guid planId, CancellationToken cancellationToken)
    {
        var plan = await database.Plans
            .Where(candidate => candidate.Id == planId)
            .Where(candidate => database.Projects.OwnedBy(owner).Any(project => project.Id == candidate.ProjectId))
            .SingleOrDefaultAsync(cancellationToken);
        if (plan is null)
        {
            return null;
        }

        var job = await database.OptimizationJobs.SingleAsync(candidate => candidate.Id == plan.JobId, cancellationToken);
        var project = await database.Projects
            .OwnedBy(owner)
            .Include(candidate => candidate.CargoSpace)
            .Include(candidate => candidate.ItemTypes)
            .SingleAsync(candidate => candidate.Id == plan.ProjectId, cancellationToken);
        return new OwnedPlan(plan, job, project);
    }

    public void AddJob(OptimizationJob job) => database.OptimizationJobs.Add(job);

    public void AddPlan(Plan plan) => database.Plans.Add(plan);

    public Task<LoadingProgress?> FindProgressAsync(Guid planId, CancellationToken cancellationToken) =>
        database.LoadingProgress.SingleOrDefaultAsync(progress => progress.PlanId == planId, cancellationToken);

    public void AddProgress(LoadingProgress progress) => database.LoadingProgress.Add(progress);

    public async Task<IReadOnlyList<ShareLink>> ListSharesAsync(Guid projectId, CancellationToken cancellationToken) =>
        await database.ShareLinks.Where(share => share.ProjectId == projectId).ToListAsync(cancellationToken);

    public void AddShare(ShareLink share) => database.ShareLinks.Add(share);

    public Task<ShareLink?> FindShareByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        database.ShareLinks.SingleOrDefaultAsync(share => share.TokenHash == tokenHash, cancellationToken);

    public async Task<OwnedPlan?> LoadSharedPlanAsync(ShareLink share, CancellationToken cancellationToken)
    {
        var plan = await database.Plans.SingleOrDefaultAsync(candidate => candidate.Id == share.PlanId && candidate.ProjectId == share.ProjectId, cancellationToken);
        if (plan is null)
        {
            return null;
        }

        var job = await database.OptimizationJobs.SingleAsync(candidate => candidate.Id == plan.JobId, cancellationToken);
        var project = await database.Projects
            .Include(candidate => candidate.CargoSpace)
            .Include(candidate => candidate.ItemTypes)
            .SingleAsync(candidate => candidate.Id == share.ProjectId, cancellationToken);
        return new OwnedPlan(plan, job, project);
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);

    public async Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new TransactionScope(await database.Database.BeginTransactionAsync(cancellationToken));

    private sealed class TransactionScope(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction) : ITransactionScope
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}

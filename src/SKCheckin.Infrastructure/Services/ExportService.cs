using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Export;
using SKCheckin.Application.Features.Export.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class ExportService : IExportService
{
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<ExportService> _logger;

    public ExportService(IUnitOfWork uow, ICurrentUserService currentUser, ILogger<ExportService> logger)
    {
        _uow = uow;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<ExportJobDto>> StartExportAsync(ExportRequest request)
    {
        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev == null) return Result<ExportJobDto>.Fail("Event not found.");

        var template = await _uow.Templates.GetWithMappingsAsync(request.TemplateId);
        if (template == null) return Result<ExportJobDto>.Fail("Template not found.");

        // Get guests
        var guestQuery = _uow.Guests.Query().Where(g => g.EventId == request.EventId && !g.IsDeleted);
        if (request.GuestIds != null && request.GuestIds.Any())
            guestQuery = guestQuery.Where(g => request.GuestIds.Contains(g.Id));

        var guests = await guestQuery.ToListAsync();

        var job = new ExportJob
        {
            EventId = request.EventId,
            TemplateId = request.TemplateId,
            Format = request.Format,
            TotalItems = guests.Count,
            FileNamePattern = request.FileNamePattern ?? "{EventCode}_{FullName}_{InvitationCode}",
            CreatedBy = _currentUser.UserName
        };

        await _uow.ExportJobs.AddAsync(job);

        foreach (var guest in guests)
        {
            await _uow.ExportJobItems.AddAsync(new ExportJobItem
            {
                ExportJobId = job.Id,
                GuestId = guest.Id,
                CreatedBy = _currentUser.UserName
            });
        }

        await _uow.SaveChangesAsync();

        _logger.LogInformation("Export job {JobId} created for event {EventId} with {Count} items", job.Id, request.EventId, guests.Count);
        return Result<ExportJobDto>.Ok(MapToDto(job));
    }

    public async Task<Result<ExportProgressDto>> GetJobStatusAsync(Guid jobId)
    {
        var job = await _uow.ExportJobs.GetByIdAsync(jobId);
        if (job == null) return Result<ExportProgressDto>.Fail("Job not found.");

        var pct = job.TotalItems > 0 ? Math.Round((double)job.CompletedItems / job.TotalItems * 100, 1) : 0;
        return Result<ExportProgressDto>.Ok(new ExportProgressDto(job.Id, job.Status, job.TotalItems, job.CompletedItems, job.FailedItems, pct));
    }

    public async Task<Result> CancelJobAsync(Guid jobId)
    {
        var job = await _uow.ExportJobs.GetByIdAsync(jobId);
        if (job == null) return Result.Fail("Job not found.");

        job.Status = ExportJobStatus.Cancelled;
        await _uow.ExportJobs.UpdateAsync(job);
        await _uow.SaveChangesAsync();
        return Result.Ok("Job cancelled.");
    }

    public async Task<Result<List<ExportJobDto>>> GetJobsByEventAsync(Guid eventId)
    {
        var jobs = await _uow.ExportJobs.Query()
            .Where(j => j.EventId == eventId)
            .OrderByDescending(j => j.CreatedAt)
            .ToListAsync();
        return Result<List<ExportJobDto>>.Ok(jobs.Select(MapToDto).ToList());
    }

    public async Task<Result<string>> GetDownloadPathAsync(Guid jobId)
    {
        var job = await _uow.ExportJobs.GetByIdAsync(jobId);
        if (job == null) return Result<string>.Fail("Job not found.");
        if (string.IsNullOrEmpty(job.ZipFilePath)) return Result<string>.Fail("Export file not ready.");
        return Result<string>.Ok(job.ZipFilePath);
    }

    private static ExportJobDto MapToDto(ExportJob j) => new(
        j.Id, j.EventId, j.TemplateId, j.Format, j.Status,
        j.TotalItems, j.CompletedItems, j.FailedItems,
        j.OutputPath, j.ZipFilePath, j.StartedAt, j.CompletedAt,
        j.ErrorMessage, j.CreatedAt
    );
}

using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Services;
using FleetAssistant.Api.Validators;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/documents")]
[Authorize(Roles = Roles.Admin)]
public class DocumentsController(DocumentService documents, ICurrentUser currentUser, IValidator<IFormFile> validator) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(DocumentUploadValidator.MaxBytes + 1024 * 1024)]
    public async Task<DocumentUploadResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (file is null)
            throw new ValidationException([new ValidationFailure("file", "Choose a file to upload.")]);
        await validator.ValidateOrThrowAsync(file, ct);
        await using var stream = file.OpenReadStream();
        return await documents.UploadAsync(currentUser.Id, file.FileName, file.ContentType, stream, ct);
    }

    [HttpGet]
    public Task<List<DocumentDto>> List(CancellationToken ct) => documents.ListAsync(ct);

    /// <summary>The original file. Shown inline (view) unless download=true.</summary>
    [HttpGet("{id:int}/file")]
    public async Task<IActionResult> GetFile(int id, [FromQuery] bool download, CancellationToken ct)
    {
        var file = await documents.GetFileAsync(id, ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        if (download) return File(file.Content, file.ContentType, file.FileName);
        var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(file.FileName);
        Response.Headers.ContentDisposition = disposition.ToString();
        return File(file.Content, file.ContentType);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await documents.DeleteAsync(id, ct);
        return NoContent();
    }
}

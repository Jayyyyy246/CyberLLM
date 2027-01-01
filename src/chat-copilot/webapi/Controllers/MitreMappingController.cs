// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using CopilotChat.WebApi.Services.MitreMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CopilotChat.WebApi.Controllers;

/// <summary>
/// Read-only defensive API endpoint that maps existing <c>LogAnalysisReport</c> findings
/// to a curated local subset of official MITRE ATT&amp;CK Enterprise techniques.
/// </summary>
[ApiController]
public sealed class MitreMappingController : ControllerBase
{
    private const long MaxRequestBodyBytes = 4 * 1024 * 1024;

    private readonly MitreMappingService _mappingService;

    public MitreMappingController(MitreMappingService mappingService)
    {
        this._mappingService = mappingService;
    }

    [Route("mitre/map")]
    [HttpPost]
    [RequestSizeLimit(MaxRequestBodyBytes)]
    [ProducesResponseType(typeof(MitreMappingResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult MapToMitre([FromBody] MitreMappingRequest? request)
    {
        MitreMappingBuildResult result = this._mappingService.Map(request);
        if (!result.IsValid)
        {
            return this.BadRequest(new { errors = result.ValidationErrors });
        }

        return this.Ok(result.Result);
    }
}

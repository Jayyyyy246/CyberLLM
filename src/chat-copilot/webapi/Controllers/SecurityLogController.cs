// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using CopilotChat.WebApi.Services.LogAnalysis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CopilotChat.WebApi.Controllers;

/// <summary>
/// Read-only API endpoint for deterministic defensive analysis of user-provided synthetic security logs.
/// Does not access host logs, execute commands, or modify system state.
/// </summary>
[ApiController]
public sealed class SecurityLogController : ControllerBase
{
    private readonly SecurityLogAnalystService _analystService;

    public SecurityLogController(SecurityLogAnalystService analystService)
    {
        this._analystService = analystService;
    }

    [Route("logs/analyze")]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult AnalyzeLogs([FromBody] LogAnalysisRequest request)
    {
        if (request is null)
        {
            return this.BadRequest(new { errors = new[] { "Request body is required." } });
        }

        LogAnalysisResult result = this._analystService.Analyze(request.RawLog);
        if (!result.IsValid)
        {
            return this.BadRequest(new { errors = result.ValidationErrors });
        }

        return this.Ok(result.Report);
    }
}

public sealed class LogAnalysisRequest
{
    public string RawLog { get; set; } = string.Empty;
}

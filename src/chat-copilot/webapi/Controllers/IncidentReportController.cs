// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using CopilotChat.WebApi.Services.IncidentReporting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CopilotChat.WebApi.Controllers;

/// <summary>
/// Stateless, read-only API endpoint that converts an existing <c>LogAnalysisReport</c>
/// into a structured, evidence-grounded <see cref="IncidentReport"/>.
/// Does not re-analyze raw logs, execute commands, or modify system state.
/// </summary>
[ApiController]
public sealed class IncidentReportController : ControllerBase
{
    private const long MaxRequestBodyBytes = 4 * 1024 * 1024;

    private readonly IncidentReportBuilder _reportBuilder;

    public IncidentReportController(IncidentReportBuilder reportBuilder)
    {
        this._reportBuilder = reportBuilder;
    }

    [Route("incidents/report")]
    [HttpPost]
    [RequestSizeLimit(MaxRequestBodyBytes)]
    [ProducesResponseType(typeof(IncidentReport), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult BuildIncidentReport([FromBody] IncidentReportRequest? request)
    {
        IncidentReportBuildResult result = this._reportBuilder.Build(request);
        if (!result.IsValid)
        {
            return this.BadRequest(new { errors = result.ValidationErrors });
        }

        return this.Ok(result.Report);
    }
}

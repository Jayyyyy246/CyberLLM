// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using CopilotChat.WebApi.Services.EvaluationReports;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CopilotChat.WebApi.Controllers;

/// <summary>
/// Strictly read-only API for listing and viewing unified evaluation JSON reports.
/// Never modifies, deletes, executes evaluations, or exposes filesystem paths.
/// </summary>
[ApiController]
public sealed class EvaluationReportsController : ControllerBase
{
    private readonly EvaluationReportReaderService _reader;

    public EvaluationReportsController(EvaluationReportReaderService reader)
    {
        this._reader = reader;
    }

    [Route("evaluations/reports")]
    [HttpGet]
    [ProducesResponseType(typeof(EvaluationReportListResponse), StatusCodes.Status200OK)]
    public IActionResult ListReports([FromQuery] int page = 1, [FromQuery] int pageSize = EvaluationReportReaderService.DefaultPageSize)
    {
        return this.Ok(this._reader.ListReports(page, pageSize));
    }

    [Route("evaluations/reports/{reportId}")]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public IActionResult GetReport([FromRoute] string reportId)
    {
        EvaluationReportReadResult result = this._reader.GetReport(reportId);
        return result.Status switch
        {
            EvaluationReadStatus.Ok => this.Ok(result.Report),
            EvaluationReadStatus.InvalidId => this.BadRequest(new { error = result.ErrorMessage }),
            EvaluationReadStatus.NotFound => this.NotFound(new { error = result.ErrorMessage }),
            EvaluationReadStatus.Corrupted => this.UnprocessableEntity(new { error = result.ErrorMessage }),
            _ => this.BadRequest(new { error = "Unable to read evaluation report." })
        };
    }
}

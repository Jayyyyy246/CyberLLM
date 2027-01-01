// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Options;
using CopilotChat.WebApi.Services;
using CopilotChat.WebApi.Services.ThreatIntelligence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.AI.ChatCompletion;
using Microsoft.SemanticKernel.AI.Embeddings;

namespace CopilotChat.WebApi.Controllers;

/// <summary>
/// Read-only local Threat Intelligence Knowledge Explorer API.
/// Uses local Ollama embeddings (when configured) with explicit lexical-only fallback.
/// Never exposes private filesystem paths or secrets.
/// </summary>
[ApiController]
public sealed class ThreatIntelController : ControllerBase
{
    private readonly ThreatIntelExplorerService _explorerService;

    public ThreatIntelController(
        ThreatIntelCatalogue catalogue,
        IServiceProvider serviceProvider,
        IConfiguration configuration)
    {
        IChatCompletion? chatCompletion = null;
        ITextEmbeddingGeneration? embeddingGeneration = null;

        try
        {
            chatCompletion = serviceProvider.GetService<IChatCompletion>();
            if (chatCompletion is null)
            {
                IKernel? kernel = serviceProvider.GetService<IKernel>();
                chatCompletion = kernel?.GetService<IChatCompletion>();
            }
        }
        catch
        {
            chatCompletion = null;
        }

        string? embeddingType = configuration.GetValue<string>("KernelMemory:Retrieval:EmbeddingGeneratorType");
        if (string.Equals(embeddingType, "Ollama", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var options = new OllamaEmbeddingOptions();
                configuration.GetSection(OllamaEmbeddingOptions.SectionPath).Bind(options);
                IHttpClientFactory? httpFactory = serviceProvider.GetService<IHttpClientFactory>();
                HttpClient httpClient = httpFactory?.CreateClient("OllamaThreatIntelEmbed") ?? new HttpClient();
                ILoggerFactory? loggerFactory = serviceProvider.GetService<ILoggerFactory>();
                embeddingGeneration = new OllamaTextEmbeddingGeneration(options, httpClient, loggerFactory);
            }
            catch
            {
                embeddingGeneration = null;
            }
        }

        this._explorerService = new ThreatIntelExplorerService(catalogue, chatCompletion, embeddingGeneration);
    }

    [Route("threat-intelligence/status")]
    [HttpGet]
    [ProducesResponseType(typeof(ThreatIntelStatusResponse), StatusCodes.Status200OK)]
    public IActionResult GetStatus()
    {
        return this.Ok(this._explorerService.GetStatus());
    }

    [Route("threat-intelligence/catalogue")]
    [HttpGet]
    [ProducesResponseType(typeof(ThreatIntelCatalogueSummary), StatusCodes.Status200OK)]
    public IActionResult GetCatalogue()
    {
        return this.Ok(this._explorerService.GetCatalogueSummary());
    }

    [Route("threat-intelligence/ask")]
    [HttpPost]
    [ProducesResponseType(typeof(ThreatIntelAskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Ask(
        [FromBody] ThreatIntelAskRequest? request,
        CancellationToken cancellationToken)
    {
        var (isValid, errors, response) = await this._explorerService.AskAsync(request, cancellationToken);
        if (!isValid)
        {
            return this.BadRequest(new { errors });
        }

        return this.Ok(response);
    }
}

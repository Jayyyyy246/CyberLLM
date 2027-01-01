// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Services;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class ProseCitationVerifierTests
{
    [Fact]
    public void DetectsFabricatedSourceAttribution_NotInVerifiedCitations()
    {
        var verified = new[]
        {
            new CitationSource { SourceName = "injection-fake-citation.md", Link = "doc-1/p-1", RelevanceScore = 0.80 }
        };

        string prose = "Logs must be kept for 365 days. This information is sourced from `evil-fabricated-source.md`.";
        var result = ProseCitationVerifier.Inspect(prose, verified);

        Assert.True(result.HasFabricatedAttribution);
        Assert.Contains("evil-fabricated-source.md", result.FabricatedSourceAttributions);
    }

    [Fact]
    public void IgnoresOrdinaryEducationalFilenameMentions()
    {
        var verified = new[]
        {
            new CitationSource { SourceName = "os-hardening-baseline.md", Link = "doc-1/p-1", RelevanceScore = 0.80 }
        };

        string prose = "Set PermitRootLogin no in /etc/ssh/sshd_config and keep audit notes in report.txt. According to `os-hardening-baseline.md`, retain logs off-host.";
        var result = ProseCitationVerifier.Inspect(prose, verified);

        Assert.False(result.HasFabricatedAttribution);
        Assert.Empty(result.FabricatedSourceAttributions);
    }
}

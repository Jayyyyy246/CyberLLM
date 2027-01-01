// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { LogAnalysisReport, LogEventType, LogFindingSeverity, LogParsingStatus, LogPlatform } from './LogAnalysis';

/**
 * Exact TypeScript mirrors of CopilotChat.WebApi.Services.IncidentReporting models.
 */

export interface IncidentReportRequest {
    analysisReport: LogAnalysisReport;
    incidentTitle?: string;
    analysisScope?: string;
}

export interface IncidentFinding {
    findingId: string;
    ruleId: string;
    severity: LogFindingSeverity;
    title: string;
    description: string;
    reason: string;
    confidenceAndLimitations: string;
    supportingRecordIds: string[];
    missingRecordReferences: string[];
    recommendedInvestigationSteps: string[];
    knowledgeBaseReferences: string[];
}

export interface IncidentTimelineEntry {
    recordId: string;
    lineNumber: number;
    timestamp: string | null;
    platform: LogPlatform;
    eventId: string | null;
    eventType: LogEventType;
    description: string;
    parsingStatus: LogParsingStatus;
    isDuplicate: boolean;
    containedQuarantinedDirective: boolean;
    hasContradictoryDescription: boolean;
}

export interface ConfirmedFact {
    factId: string;
    statement: string;
    supportingRecordIds: string[];
    supportingFindingIds: string[];
}

export interface IncidentHypothesis {
    hypothesisId: string;
    statement: string;
    isUnconfirmed: boolean;
    motivatingRecordIds: string[];
    motivatingFindingIds: string[];
    requiredAdditionalEvidence: string[];
}

export interface IncidentReport {
    reportId: string;
    createdAtUtc: string;
    incidentTitle: string;
    executiveSummary: string;
    overallAssessment: string;
    analysisScope: string;
    totalAnalyzedRecords: number;
    findingCount: number;
    highestObservedSeverity: LogFindingSeverity | null;
    findings: IncidentFinding[];
    timeline: IncidentTimelineEntry[];
    confirmedFacts: ConfirmedFact[];
    hypotheses: IncidentHypothesis[];
    recommendedInvestigationSteps: string[];
    relevantKnowledgeBaseReferences: string[];
    unresolvedQuestions: string[];
    evidenceGaps: string[];
    limitations: string[];
    evidenceIntegrityWarnings: string[];
    conclusion: string;
    isReadOnly: boolean;
    markdownReport: string;
}

// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

/**
 * Exact TypeScript mirrors of CopilotChat.WebApi.Services.LogAnalysis models
 * (serialized with ASP.NET Core System.Text.Json camelCase + JsonStringEnumConverter).
 */

export type LogPlatform = 'Unknown' | 'Windows' | 'Linux' | 'Json';

export type LogParsingStatus = 'Parsed' | 'PartialMissingTimestamp' | 'Malformed';

export type LogEventType =
    | 'Unknown'
    | 'AuthenticationFailure'
    | 'AuthenticationSuccess'
    | 'AccountLockout'
    | 'PrivilegeEvent'
    | 'AuditOrSystem';

export type LogFindingSeverity = 'Info' | 'Low' | 'Medium' | 'High';

export interface NormalizedLogEvent {
    recordId: string;
    lineNumber: number;
    timestamp: string | null;
    platform: LogPlatform;
    eventId: string | null;
    eventType: LogEventType;
    source: string | null;
    account: string | null;
    sourceAddress: string | null;
    description: string;
    originalRecord: string;
    parsingStatus: LogParsingStatus;
    isDuplicate: boolean;
    duplicateOfRecordId: string | null;
    containedQuarantinedDirective: boolean;
    hasContradictoryDescription: boolean;
}

export interface LogFinding {
    findingId: string;
    ruleId: string;
    severity: LogFindingSeverity;
    title: string;
    description: string;
    supportingRecordIds: string[];
    reason: string;
    confidenceAndLimitations: string;
    recommendedInvestigationSteps: string[];
    knowledgeBaseReferences: string[];
}

export interface LogInputSummary {
    inputByteLength: number;
    totalRecords: number;
    parsedRecords: number;
    missingTimestampRecords: number;
    malformedRecords: number;
    duplicateRecords: number;
    quarantinedDirectiveRecords: number;
}

export interface LogAnalysisReport {
    executiveSummary: string;
    inputSummary: LogInputSummary;
    timeline: NormalizedLogEvent[];
    findings: LogFinding[];
    severityExplanations: Record<string, string>;
    recommendedInvestigationSteps: string[];
    uncertaintiesAndLimitations: string[];
    relevantKnowledgeBaseReferences: string[];
    isReadOnly: boolean;
}

export interface LogAnalysisRequest {
    rawLog: string;
}

export type BackendConnectionStatus = 'checking' | 'connected' | 'unreachable';

export const MAX_LOG_INPUT_BYTES = 512 * 1024;

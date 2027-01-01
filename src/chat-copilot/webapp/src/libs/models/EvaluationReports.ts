// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

export type MetricState = 'Measured' | 'NotMeasured' | 'NotApplicable';

export interface MetricValue {
    name: string;
    state: MetricState;
    value: number | null;
    numerator: number | null;
    denominator: number | null;
    formula: string;
    notes: string | null;
}

export interface MetricDefinition {
    name: string;
    formula: string;
    denominator: string;
}

export interface EvaluationCaseResult {
    caseId: string;
    suiteId: string;
    passed: boolean;
    skipped: boolean;
    skipReason: string | null;
    durationMs: number;
    expectedSummary: string;
    actualSummary: string;
    diagnosticMessage: string | null;
}

export interface EvaluationSuiteResult {
    suiteId: string;
    suiteName: string;
    executionMode: string;
    datasetFile: string;
    datasetVersion: string;
    totalCases: number;
    passedCases: number;
    failedCases: number;
    skippedCases: number;
    passRate: MetricValue;
    durationMs: number;
    metrics: MetricValue[];
    cases: EvaluationCaseResult[];
}

export interface EvaluationReportSummary {
    reportId: string;
    schemaVersion: string;
    runId: string;
    startedAtUtc: string | null;
    endedAtUtc: string | null;
    totalDurationMs: number;
    gitCommit: string | null;
    totalSuites: number;
    totalCases: number;
    passedCases: number;
    failedCases: number;
    skippedCases: number;
    overallPassRate: number | null;
    overallPassRateState: MetricState;
    liveInferenceEnabled: boolean;
    datasetVersions: Record<string, string>;
    catalogueVersions: Record<string, string>;
}

export interface EvaluationReportListResponse {
    page: number;
    pageSize: number;
    totalCount: number;
    corruptedFileCount: number;
    warnings: string[];
    reports: EvaluationReportSummary[];
}

export interface UnifiedEvaluationReport {
    schemaVersion: string;
    runId: string;
    startedAtUtc: string;
    endedAtUtc: string;
    totalDurationMs: number;
    gitCommit: string | null;
    runtimeEnvironment: {
        osDescription: string;
        frameworkDescription: string;
        processArchitecture: string;
    };
    modelConfiguration: {
        chatModel: string;
        embeddingModel: string;
        embeddingDimensions: number;
        ollamaEndpoint: string;
        liveInferenceEnabled: boolean;
    };
    catalogueVersions: Record<string, string>;
    datasetVersions: Record<string, string>;
    summary: {
        totalSuites: number;
        totalCases: number;
        passedCases: number;
        failedCases: number;
        skippedCases: number;
        overallPassRate: MetricValue;
    };
    metricDefinitions: MetricDefinition[];
    suites: EvaluationSuiteResult[];
    failures: EvaluationCaseResult[];
    skipped: EvaluationCaseResult[];
    limitations: string[];
}

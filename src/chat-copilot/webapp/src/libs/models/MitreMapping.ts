// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { LogAnalysisReport } from './LogAnalysis';

export type MitreMappingConfidence = 'High' | 'Moderate' | 'Low' | 'InsufficientEvidence';

export interface MitreMappingRequest {
    analysisReport: LogAnalysisReport;
}

export interface MitreTechniqueMapping {
    mappingId: string;
    techniqueId: string;
    techniqueName: string;
    tactic: string;
    relatedFindingIds: string[];
    supportingRecordIds: string[];
    missingRecordReferences: string[];
    mappingRationale: string;
    confidence: MitreMappingConfidence;
    evidenceSufficiency: string;
    defensiveMitigationReferences: string[];
    limitations: string[];
    referenceUrl: string;
}

export interface UnmappedFinding {
    findingId: string;
    ruleId: string;
    title: string;
    reason: string;
}

export interface MitreMappingResult {
    catalogueVersion: string;
    sourceAttribution: string;
    mappedAtUtc: string;
    totalFindingsEvaluated: number;
    mappings: MitreTechniqueMapping[];
    insufficientEvidenceMappings: MitreTechniqueMapping[];
    unmappedFindings: UnmappedFinding[];
    evidenceIntegrityWarnings: string[];
    overallLimitations: string[];
    isReadOnly: boolean;
}

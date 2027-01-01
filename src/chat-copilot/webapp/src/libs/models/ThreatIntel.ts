// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

export interface ThreatIntelAskRequest {
    question: string;
    previousQuestion?: string;
    useLocalLlm?: boolean;
}

export interface ThreatIntelSourceReference {
    documentId: string;
    title: string;
    category: string;
    version: string;
    primarySourceName: string;
    sourceUrl: string;
    publicationDate: string | null;
    relevanceScore: number;
    lexicalScore: number;
    semanticScore: number | null;
    combinedScore: number;
    snippet: string;
}

export interface ThreatIntelAskResponse {
    answer: string;
    evidenceStatus: 'Sufficient' | 'Insufficient' | 'Ambiguous' | 'Conflicting';
    retrievalMode: 'Hybrid' | 'LexicalOnly';
    embeddingModel: string | null;
    catalogueVersion: string;
    retrievedDocuments: ThreatIntelSourceReference[];
    verifiedCitations: ThreatIntelSourceReference[];
    limitations: string[];
    catalogueWarnings: string[];
    fabricatedAttributionWarnings: string[];
    quarantinedDirectiveCount: number;
    usedLocalLlm: boolean;
    isReadOnly: boolean;
}

export interface ThreatIntelCatalogueSummary {
    catalogueVersion: string;
    documentCount: number;
    embeddedDocumentCount: number;
    corruptedRecordCount: number;
    embeddingModel: string | null;
    catalogueWarnings: string[];
    documents: ThreatIntelSourceReference[];
}

export interface ThreatIntelStatusResponse {
    catalogueVersion: string;
    documentCount: number;
    embeddedDocumentCount: number;
    corruptedRecordCount: number;
    embeddingModel: string | null;
    semanticConfigured: boolean;
    isReadOnly: boolean;
}

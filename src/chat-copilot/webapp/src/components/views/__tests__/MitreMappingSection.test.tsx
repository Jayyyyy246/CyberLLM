// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { FluentProvider } from '@fluentui/react-components';
import * as React from 'react';
import { createRoot, Root } from 'react-dom/client';
import { act } from 'react-dom/test-utils';
import { LogAnalysisReport } from '../../../libs/models/LogAnalysis';
import { MitreMappingResult } from '../../../libs/models/MitreMapping';
import { MitreMappingService, MitreMappingServiceError } from '../../../libs/services/MitreMappingService';
import { semanticKernelDarkTheme } from '../../../styles';
import { MitreMappingSection } from '../MitreMappingSection';

jest.mock('@azure/msal-react', () => ({
    useMsal: () => ({ instance: {}, inProgress: 'none' }),
}));

const sampleAnalysis: LogAnalysisReport = {
    executiveSummary: 'Summary',
    inputSummary: {
        inputByteLength: 100,
        totalRecords: 1,
        parsedRecords: 1,
        missingTimestampRecords: 0,
        malformedRecords: 0,
        duplicateRecords: 0,
        quarantinedDirectiveRecords: 0,
    },
    timeline: [],
    findings: [],
    severityExplanations: {},
    recommendedInvestigationSteps: [],
    uncertaintiesAndLimitations: [],
    relevantKnowledgeBaseReferences: [],
    isReadOnly: true,
};

const sampleResult: MitreMappingResult = {
    catalogueVersion: 'Enterprise-v16.1-local-subset-1.0.0',
    sourceAttribution: 'MITRE ATT&CK Enterprise Matrix (https://attack.mitre.org/)',
    mappedAtUtc: '2026-12-26T12:00:00Z',
    totalFindingsEvaluated: 3,
    mappings: [
        {
            mappingId: 'MITRE-001',
            techniqueId: 'T1110',
            techniqueName: 'Brute Force',
            tactic: 'Credential Access',
            relatedFindingIds: ['FND-001'],
            supportingRecordIds: ['EVT-0001', 'EVT-0002'],
            missingRecordReferences: [],
            mappingRationale: 'Repeated failures <script>alert(1)</script>',
            confidence: 'Low',
            evidenceSufficiency: 'Partial',
            defensiveMitigationReferences: ['M1032 — Multi-factor Authentication'],
            limitations: ['Not proof of compromise.'],
            referenceUrl: 'https://attack.mitre.org/techniques/T1110/',
        },
    ],
    insufficientEvidenceMappings: [
        {
            mappingId: 'MITRE-002',
            techniqueId: 'T1078',
            techniqueName: 'Valid Accounts',
            tactic: 'Initial Access',
            relatedFindingIds: ['FND-002'],
            supportingRecordIds: [],
            missingRecordReferences: ['EVT-9999'],
            mappingRationale: 'Insufficient evidence.',
            confidence: 'InsufficientEvidence',
            evidenceSufficiency: 'Insufficient',
            defensiveMitigationReferences: [],
            limitations: ['Missing record ref.'],
            referenceUrl: 'https://attack.mitre.org/techniques/T1078/',
        },
    ],
    unmappedFindings: [
        {
            findingId: 'FND-003',
            ruleId: 'LOG-RULE-007',
            title: 'Malformed record',
            reason: 'Parsing issue, not a technique.',
        },
    ],
    evidenceIntegrityWarnings: ['Missing record EVT-9999'],
    overallLimitations: ['Defensive triage aid only.'],
    isReadOnly: true,
};

function createMockService(overrides: Partial<MitreMappingService>): MitreMappingService {
    return {
        mapToMitre: jest.fn().mockResolvedValue(sampleResult),
        ...overrides,
    } as unknown as MitreMappingService;
}

describe('MitreMappingSection', () => {
    let container: HTMLDivElement;
    let root: Root;

    beforeEach(() => {
        (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        container = document.createElement('div');
        document.body.appendChild(container);
        root = createRoot(container);
    });

    afterEach(() => {
        act(() => {
            root.unmount();
        });
        container.remove();
        jest.restoreAllMocks();
    });

    const renderSection = async (service: MitreMappingService) => {
        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <MitreMappingSection analysisReport={sampleAnalysis} service={service} />
                </FluentProvider>,
            );
            await Promise.resolve();
        });
    };

    const q = (testId: string): HTMLElement | null => container.querySelector(`[data-testid="${testId}"]`);

    it('renders mappings, insufficient evidence, unmapped findings, warnings, and escapes HTML safely', async () => {
        await renderSection(createMockService({}));

        await act(async () => {
            q('generate-mitre-mapping-button')?.click();
            await Promise.resolve();
        });

        expect(q('mitre-mapping-T1110')?.textContent).toContain('Brute Force');
        expect(q('mitre-mapping-T1110')?.textContent).toContain('EVT-0001, EVT-0002');
        expect(q('mitre-mapping-T1110')?.textContent).toContain('<script>alert(1)</script>');
        expect(container.querySelectorAll('script').length).toBe(0);
        expect(q('mitre-insufficient-section')?.textContent).toContain('T1078');
        expect(q('mitre-unmapped-section')?.textContent).toContain('LOG-RULE-007');
        expect(q('mitre-integrity-warnings')?.textContent).toContain('EVT-9999');
    });

    it('renders empty message when no technique mappings qualify', async () => {
        await renderSection(
            createMockService({
                mapToMitre: jest.fn().mockResolvedValue({
                    ...sampleResult,
                    mappings: [],
                    insufficientEvidenceMappings: [],
                }),
            }),
        );

        await act(async () => {
            q('generate-mitre-mapping-button')?.click();
            await Promise.resolve();
        });

        expect(q('mitre-mapping-results')?.textContent).toContain('No technique mappings met evidence thresholds.');
    });

    it('prevents duplicate submissions while mapping is in flight', async () => {
        let resolvePromise!: (val: MitreMappingResult) => void;
        const mapToMitre = jest.fn(
            () =>
                new Promise<MitreMappingResult>((resolve) => {
                    resolvePromise = resolve;
                }),
        );
        await renderSection(createMockService({ mapToMitre }));

        await act(async () => {
            q('generate-mitre-mapping-button')?.click();
            await Promise.resolve();
        });

        const btn = q('generate-mitre-mapping-button') as HTMLButtonElement;
        expect(btn.disabled).toBe(true);
        expect(btn.textContent).toContain('Mapping...');

        act(() => {
            btn.click();
        });
        expect(mapToMitre).toHaveBeenCalledTimes(1);

        await act(async () => {
            resolvePromise(sampleResult);
            await Promise.resolve();
        });

        expect((q('generate-mitre-mapping-button') as HTMLButtonElement).disabled).toBe(false);
    });

    it('displays validation errors cleanly', async () => {
        await renderSection(
            createMockService({
                mapToMitre: jest
                    .fn()
                    .mockRejectedValue(new MitreMappingServiceError('analysisReport is required.', 400, false)),
            }),
        );

        await act(async () => {
            q('generate-mitre-mapping-button')?.click();
            await Promise.resolve();
        });

        expect(q('mitre-error-banner')?.textContent).toContain('analysisReport is required.');
    });
});

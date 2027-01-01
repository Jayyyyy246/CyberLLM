// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { FluentProvider } from '@fluentui/react-components';
import * as React from 'react';
import { createRoot, Root } from 'react-dom/client';
import { act } from 'react-dom/test-utils';
import { IncidentReport } from '../../../libs/models/IncidentReport';
import { LogAnalysisReport } from '../../../libs/models/LogAnalysis';
import { IncidentReportService, IncidentReportServiceError } from '../../../libs/services/IncidentReportService';
import { semanticKernelDarkTheme } from '../../../styles';
import { IncidentReportSection } from '../IncidentReportSection';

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

const sampleIncidentReport: IncidentReport = {
    reportId: 'IR-20261226-ABCD1234',
    createdAtUtc: '2026-12-26T12:00:00Z',
    incidentTitle: 'Synthetic Triage <script>alert(1)</script>',
    executiveSummary: 'Read-only report compiled from 1 record.',
    overallAssessment: 'Moderate triage priority.',
    analysisScope: 'Synthetic scope',
    totalAnalyzedRecords: 1,
    findingCount: 1,
    highestObservedSeverity: 'Medium',
    findings: [
        {
            findingId: 'FND-001',
            ruleId: 'LOG-RULE-001',
            severity: 'Medium',
            title: 'Repeated auth failures',
            description: 'Three failures observed.',
            reason: 'Threshold reached.',
            confidenceAndLimitations: 'Heuristic only.',
            supportingRecordIds: ['EVT-0001'],
            missingRecordReferences: [],
            recommendedInvestigationSteps: ['Verify with IAM owner.'],
            knowledgeBaseReferences: ['incident-response'],
        },
    ],
    timeline: [],
    confirmedFacts: [
        {
            factId: 'FACT-001',
            statement: 'Rule LOG-RULE-001 triggered finding FND-001.',
            supportingRecordIds: ['EVT-0001'],
            supportingFindingIds: ['FND-001'],
        },
    ],
    hypotheses: [
        {
            hypothesisId: 'HYP-001',
            statement: 'UNCONFIRMED: Could reflect mistyped password or credential guessing.',
            isUnconfirmed: true,
            motivatingRecordIds: ['EVT-0001'],
            motivatingFindingIds: ['FND-001'],
            requiredAdditionalEvidence: ['Check IdP MFA logs.'],
        },
    ],
    recommendedInvestigationSteps: ['Verify with IAM owner.'],
    relevantKnowledgeBaseReferences: ['incident-response'],
    unresolvedQuestions: ['Was the activity authorized?'],
    evidenceGaps: ['External MFA logs missing.'],
    limitations: ['Batch heuristic only.'],
    evidenceIntegrityWarnings: [],
    conclusion: 'Available evidence does NOT establish a confirmed breach.',
    isReadOnly: true,
    markdownReport: '# Synthetic Triage\n\n## Confirmed Facts\n',
};

function createMockService(overrides: Partial<IncidentReportService>): IncidentReportService {
    const mock = {
        generateReport: jest.fn().mockResolvedValue(sampleIncidentReport),
        ...overrides,
    };
    return mock as unknown as IncidentReportService;
}

describe('IncidentReportSection', () => {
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

    const renderSection = async (service: IncidentReportService) => {
        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <IncidentReportSection analysisReport={sampleAnalysis} service={service} />
                </FluentProvider>,
            );
            await Promise.resolve();
        });
    };

    const q = (testId: string): HTMLElement | null => container.querySelector(`[data-testid="${testId}"]`);

    it('renders report preview with separated confirmed facts, hypotheses, evidence refs, and safe HTML escaping', async () => {
        await renderSection(createMockService({}));

        await act(async () => {
            q('generate-incident-report-button')?.click();
            await Promise.resolve();
        });

        expect(q('incident-report-preview')?.textContent).toContain('IR-20261226-ABCD1234');
        expect(q('ir-confirmed-facts')?.textContent).toContain('FACT-001');
        expect(q('ir-confirmed-facts')?.textContent).toContain('EVT-0001');
        expect(q('ir-hypotheses')?.textContent).toContain('HYP-001');
        expect(q('ir-hypotheses')?.textContent).toContain('UNCONFIRMED');
        expect(q('ir-conclusion')?.textContent).toContain('does NOT establish a confirmed breach');

        // XSS safety: script tag rendered literally, never executed or injected
        expect(q('incident-report-preview')?.textContent).toContain('<script>alert(1)</script>');
        expect(container.querySelectorAll('script').length).toBe(0);
    });

    it('exports JSON and Markdown reports cleanly', async () => {
        const createObjectURL = jest.fn().mockReturnValue('blob:mock-ir');
        const revokeObjectURL = jest.fn();
        Object.defineProperty(URL, 'createObjectURL', { value: createObjectURL, configurable: true });
        Object.defineProperty(URL, 'revokeObjectURL', { value: revokeObjectURL, configurable: true });
        const clickSpy = jest.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

        await renderSection(createMockService({}));
        await act(async () => {
            q('generate-incident-report-button')?.click();
            await Promise.resolve();
        });

        act(() => {
            q('ir-export-json-button')?.click();
            q('ir-export-markdown-button')?.click();
        });

        expect(createObjectURL).toHaveBeenCalledTimes(2);
        expect(clickSpy).toHaveBeenCalledTimes(2);
        expect(revokeObjectURL).toHaveBeenCalledTimes(2);
    });

    it('prevents duplicate clicks while generating report', async () => {
        let resolvePromise!: (value: IncidentReport) => void;
        const generateReport = jest.fn(
            () =>
                new Promise<IncidentReport>((resolve) => {
                    resolvePromise = resolve;
                }),
        );
        await renderSection(createMockService({ generateReport }));

        await act(async () => {
            q('generate-incident-report-button')?.click();
            await Promise.resolve();
        });

        const btn = q('generate-incident-report-button') as HTMLButtonElement;
        expect(btn.disabled).toBe(true);
        expect(btn.textContent).toContain('Generating...');

        act(() => {
            btn.click();
        });
        expect(generateReport).toHaveBeenCalledTimes(1);

        await act(async () => {
            resolvePromise(sampleIncidentReport);
            await Promise.resolve();
        });

        expect((q('generate-incident-report-button') as HTMLButtonElement).disabled).toBe(false);
    });

    it('handles validation errors from backend cleanly', async () => {
        const generateReport = jest
            .fn()
            .mockRejectedValue(new IncidentReportServiceError('analysisReport is required.', 400, false));
        await renderSection(createMockService({ generateReport }));

        await act(async () => {
            q('generate-incident-report-button')?.click();
            await Promise.resolve();
        });

        expect(q('ir-error-banner')?.textContent).toContain('analysisReport is required.');
    });

    it('renders empty hypotheses message cleanly when report has no hypotheses', async () => {
        const emptyHypReport: IncidentReport = {
            ...sampleIncidentReport,
            findingCount: 0,
            findings: [],
            hypotheses: [],
        };
        await renderSection(
            createMockService({
                generateReport: jest.fn().mockResolvedValue(emptyHypReport),
            }),
        );

        await act(async () => {
            q('generate-incident-report-button')?.click();
            await Promise.resolve();
        });

        expect(q('ir-hypotheses')?.textContent).toContain('No interpretive hypotheses generated');
    });
});

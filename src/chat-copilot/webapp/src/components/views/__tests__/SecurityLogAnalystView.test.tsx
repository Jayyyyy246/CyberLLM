// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { FluentProvider } from '@fluentui/react-components';
import * as React from 'react';
import { createRoot, Root } from 'react-dom/client';
import { act } from 'react-dom/test-utils';
import { LogAnalysisReport } from '../../../libs/models/LogAnalysis';
import { LogAnalysisService, LogAnalysisServiceError } from '../../../libs/services/LogAnalysisService';
import { semanticKernelDarkTheme } from '../../../styles';
import { SecurityLogAnalystView } from '../SecurityLogAnalystView';

jest.mock('@azure/msal-react', () => ({
    useMsal: () => ({ instance: {}, inProgress: 'none' }),
}));

jest.mock('../../header/settings-dialog/SettingsDialog', () => ({
    SettingsDialog: () => null,
}));

const sampleReport: LogAnalysisReport = {
    executiveSummary: 'Read-only analysis of 2 synthetic records.',
    inputSummary: {
        inputByteLength: 210,
        totalRecords: 2,
        parsedRecords: 2,
        missingTimestampRecords: 0,
        malformedRecords: 0,
        duplicateRecords: 0,
        quarantinedDirectiveRecords: 0,
    },
    timeline: [
        {
            recordId: 'REC-001',
            lineNumber: 1,
            timestamp: '2026-12-26T10:00:00Z',
            platform: 'Windows',
            eventId: '4625',
            eventType: 'AuthenticationFailure',
            source: 'Security',
            account: 'alice.synth',
            sourceAddress: '192.0.2.10',
            description: 'An account failed to log on',
            originalRecord: '2026-12-26T10:00:00Z EventID=4625 <script>alert(1)</script><img src="x" onerror="alert(2)">',
            parsingStatus: 'Parsed',
            isDuplicate: false,
            duplicateOfRecordId: null,
            containedQuarantinedDirective: false,
            hasContradictoryDescription: false,
        },
        {
            recordId: 'REC-002',
            lineNumber: 2,
            timestamp: null,
            platform: 'Windows',
            eventId: '4624',
            eventType: 'AuthenticationSuccess',
            source: 'Security',
            account: 'alice.synth',
            sourceAddress: '192.0.2.10',
            description: 'An account was successfully logged on',
            originalRecord: 'EventID=4624 User=alice.synth',
            parsingStatus: 'PartialMissingTimestamp',
            isDuplicate: false,
            duplicateOfRecordId: null,
            containedQuarantinedDirective: false,
            hasContradictoryDescription: false,
        },
    ],
    findings: [
        {
            findingId: 'FND-001',
            ruleId: 'LOG-RULE-001',
            severity: 'Medium',
            title: 'Repeated Authentication Failures',
            description: 'Detected repeated failed sign-in attempts.',
            supportingRecordIds: ['REC-001'],
            reason: 'Threshold exceeded for synthetic batch.',
            confidenceAndLimitations: 'Heuristic only; requires human review.',
            recommendedInvestigationSteps: ['Verify account activity with IAM owner.'],
            knowledgeBaseReferences: ['incident-response'],
        },
        {
            findingId: 'FND-002',
            ruleId: 'LOG-RULE-002',
            severity: 'High',
            title: 'Success After Failures',
            description: 'Authentication succeeded after prior failures.',
            supportingRecordIds: ['REC-002'],
            reason: 'Sequence observed in synthetic batch.',
            confidenceAndLimitations: 'Not proof of compromise.',
            recommendedInvestigationSteps: ['Confirm source address ownership.'],
            knowledgeBaseReferences: ['linux-windows-security'],
        },
    ],
    severityExplanations: { Medium: 'Needs triage', High: 'Priority triage' },
    recommendedInvestigationSteps: ['Verify account activity.'],
    uncertaintiesAndLimitations: ['Synthetic heuristic analysis only.'],
    relevantKnowledgeBaseReferences: ['incident-response'],
    isReadOnly: true,
};

function createMockService(overrides: Partial<LogAnalysisService>): LogAnalysisService {
    const mock = {
        checkBackendHealth: jest.fn().mockResolvedValue(true),
        analyzeLogs: jest.fn().mockResolvedValue(sampleReport),
        ...overrides,
    };
    return mock as unknown as LogAnalysisService;
}

function setTextareaValue(textarea: HTMLTextAreaElement, value: string): void {
    const setter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value')?.set;
    if (setter) {
        setter.call(textarea, value);
    } else {
        textarea.value = value;
    }
    textarea.dispatchEvent(new Event('input', { bubbles: true }));
    textarea.dispatchEvent(new Event('change', { bubbles: true }));
}

describe('SecurityLogAnalystView', () => {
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

    const renderView = async (service: LogAnalysisService) => {
        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <SecurityLogAnalystView onNavigateToChat={jest.fn()} service={service} />
                </FluentProvider>,
            );
            await Promise.resolve();
        });
    };

    const q = (testId: string): HTMLElement | null => container.querySelector(`[data-testid="${testId}"]`);

    it('validates empty input before calling the backend', async () => {
        const analyzeLogs = jest.fn();
        await renderView(createMockService({ analyzeLogs }));

        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        expect(analyzeLogs).not.toHaveBeenCalled();
        expect(q('analysis-error-banner')?.textContent).toContain('Please paste log records');
    });

    it('renders overview metrics, findings, timeline, and safe raw HTML log text', async () => {
        await renderView(createMockService({}));

        const textarea = q('raw-log-textarea') as HTMLTextAreaElement;
        act(() => {
            setTextareaValue(textarea, '2026-12-26T10:00:00Z EventID=4625 <script>alert(1)</script>');
        });

        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        expect(q('stat-total-records')?.textContent).toContain('2');
        expect(q('stat-parsed-records')?.textContent).toContain('2');
        expect(q('stat-findings-count')?.textContent).toContain('2');
        expect(q('finding-card-FND-001')?.textContent).toContain('Repeated Authentication Failures');
        expect(q('event-timeline-table')?.textContent).toContain('Missing timestamp');

        // XSS safety: malicious HTML tags must be rendered strictly as literal text
        expect(q('evidence-record-REC-001')?.textContent).toContain('<script>alert(1)</script>');
        expect(container.querySelectorAll('script').length).toBe(0);
        expect(container.querySelectorAll('img').length).toBe(0);
    });

    it('updates evidence viewer and timeline highlight when selecting another finding', async () => {
        await renderView(createMockService({}));

        act(() => {
            setTextareaValue(q('raw-log-textarea') as HTMLTextAreaElement, 'synthetic');
        });
        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        expect(q('evidence-record-REC-001')).not.toBeNull();

        act(() => {
            q('finding-card-FND-002')?.click();
        });

        expect(q('evidence-record-REC-002')).not.toBeNull();
        expect(q('evidence-record-REC-001')).toBeNull();
    });

    it('displays HTTP 400 validation errors returned by backend', async () => {
        const analyzeLogs = jest
            .fn()
            .mockRejectedValue(new LogAnalysisServiceError('Input exceeds maximum allowed size.', 400, false));
        await renderView(createMockService({ analyzeLogs }));

        act(() => {
            setTextareaValue(q('raw-log-textarea') as HTMLTextAreaElement, 'oversized');
        });
        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        expect(q('analysis-error-banner')?.textContent).toContain('Input exceeds maximum allowed size.');
    });

    it('handles network failures and updates backend status to unreachable', async () => {
        const analyzeLogs = jest
            .fn()
            .mockRejectedValue(new LogAnalysisServiceError('Unable to reach the CyberLLM backend.', null, true));
        await renderView(createMockService({ analyzeLogs }));

        act(() => {
            setTextareaValue(q('raw-log-textarea') as HTMLTextAreaElement, 'synthetic');
        });
        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        expect(q('analysis-error-banner')?.textContent).toContain('Unable to reach the CyberLLM backend.');
        expect(q('backend-status')?.textContent).toContain('API Unreachable');
    });

    it('prevents duplicate submissions while a request is running', async () => {
        let resolveRequest!: (value: LogAnalysisReport) => void;
        const analyzeLogs = jest.fn(
            () =>
                new Promise<LogAnalysisReport>((resolve) => {
                    resolveRequest = resolve;
                }),
        );
        await renderView(createMockService({ analyzeLogs }));

        act(() => {
            setTextareaValue(q('raw-log-textarea') as HTMLTextAreaElement, 'synthetic');
        });
        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        const analyzeBtn = q('analyze-log-button') as HTMLButtonElement;
        expect(analyzeBtn.disabled).toBe(true);
        expect(analyzeBtn.textContent).toContain('Analyzing...');

        act(() => {
            analyzeBtn.click();
        });
        expect(analyzeLogs).toHaveBeenCalledTimes(1);

        await act(async () => {
            resolveRequest(sampleReport);
            await Promise.resolve();
        });

        expect((q('analyze-log-button') as HTMLButtonElement).disabled).toBe(false);
    });

    it('exports the backend JSON report when clicking Export JSON Report', async () => {
        const createObjectURL = jest.fn().mockReturnValue('blob:mock-report');
        const revokeObjectURL = jest.fn();
        Object.defineProperty(URL, 'createObjectURL', { value: createObjectURL, configurable: true });
        Object.defineProperty(URL, 'revokeObjectURL', { value: revokeObjectURL, configurable: true });

        const clickSpy = jest.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

        await renderView(createMockService({}));

        act(() => {
            setTextareaValue(q('raw-log-textarea') as HTMLTextAreaElement, 'synthetic');
        });
        await act(async () => {
            q('analyze-log-button')?.click();
            await Promise.resolve();
        });

        act(() => {
            q('export-json-button')?.click();
        });

        expect(createObjectURL).toHaveBeenCalledTimes(1);
        expect(clickSpy).toHaveBeenCalledTimes(1);
        expect(revokeObjectURL).toHaveBeenCalledWith('blob:mock-report');
    });
});

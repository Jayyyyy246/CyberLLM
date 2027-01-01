// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { FluentProvider } from '@fluentui/react-components';
import * as React from 'react';
import { createRoot, Root } from 'react-dom/client';
import { act } from 'react-dom/test-utils';
import { EvaluationReportListResponse, UnifiedEvaluationReport } from '../../../libs/models/EvaluationReports';
import { EvaluationReportsService } from '../../../libs/services/EvaluationReportsService';
import { semanticKernelDarkTheme } from '../../../styles';
import { EvaluationCenterView } from '../EvaluationCenterView';

const mockMsalValue = { instance: {}, inProgress: 'none' };
jest.mock('@azure/msal-react', () => ({
    useMsal: () => mockMsalValue,
}));

const listCompatible: EvaluationReportListResponse = {
    page: 1,
    pageSize: 20,
    totalCount: 2,
    corruptedFileCount: 0,
    warnings: [],
    reports: [
        {
            reportId: 'unified-eval-report-20261226-090000-bbbbbb',
            schemaVersion: '1.0.0',
            runId: 'run-b',
            startedAtUtc: '2026-12-26T09:00:00Z',
            endedAtUtc: '2026-12-26T09:00:01Z',
            totalDurationMs: 200,
            gitCommit: 'abc1234',
            totalSuites: 1,
            totalCases: 4,
            passedCases: 4,
            failedCases: 0,
            skippedCases: 0,
            overallPassRate: 1.0,
            overallPassRateState: 'Measured',
            liveInferenceEnabled: false,
            datasetVersions: { 'threat-intel-v1.json': '1.0.0' },
            catalogueVersions: { threat_intel: 'TI-KB-2026.12-1.0.0' },
        },
        {
            reportId: 'unified-eval-report-20261226-080000-aaaaaa',
            schemaVersion: '1.0.0',
            runId: 'run-a',
            startedAtUtc: '2026-12-26T08:00:00Z',
            endedAtUtc: '2026-12-26T08:00:01Z',
            totalDurationMs: 180,
            gitCommit: 'abc1234',
            totalSuites: 1,
            totalCases: 4,
            passedCases: 3,
            failedCases: 1,
            skippedCases: 0,
            overallPassRate: 0.75,
            overallPassRateState: 'Measured',
            liveInferenceEnabled: false,
            datasetVersions: { 'threat-intel-v1.json': '1.0.0' },
            catalogueVersions: { threat_intel: 'TI-KB-2026.12-1.0.0' },
        },
    ],
};

const sampleDetail: UnifiedEvaluationReport = {
    schemaVersion: '1.0.0',
    runId: 'run-b',
    startedAtUtc: '2026-12-26T09:00:00Z',
    endedAtUtc: '2026-12-26T09:00:01Z',
    totalDurationMs: 200,
    gitCommit: 'abc1234',
    runtimeEnvironment: {
        osDescription: 'Windows',
        frameworkDescription: '.NET 8',
        processArchitecture: 'X64',
    },
    modelConfiguration: {
        chatModel: 'qwen2.5:3b',
        embeddingModel: 'nomic-embed-text',
        embeddingDimensions: 768,
        ollamaEndpoint: 'http://localhost:11434',
        liveInferenceEnabled: false,
    },
    catalogueVersions: { threat_intel: 'TI-KB-2026.12-1.0.0' },
    datasetVersions: { 'threat-intel-v1.json': '1.0.0' },
    summary: {
        totalSuites: 1,
        totalCases: 4,
        passedCases: 4,
        failedCases: 0,
        skippedCases: 0,
        overallPassRate: {
            name: 'overall_pass_rate',
            state: 'Measured',
            value: 1.0,
            numerator: 4,
            denominator: 4,
            formula: 'passed / executed',
            notes: null,
        },
    },
    metricDefinitions: [],
    suites: [
        {
            suiteId: 'threat-intel',
            suiteName: 'Threat Intel Explorer',
            executionMode: 'Deterministic',
            datasetFile: 'threat-intel-v1.json',
            datasetVersion: '1.0.0',
            totalCases: 4,
            passedCases: 4,
            failedCases: 0,
            skippedCases: 0,
            passRate: {
                name: 'pass_rate',
                state: 'Measured',
                value: 1.0,
                numerator: 4,
                denominator: 4,
                formula: 'passed / executed',
                notes: null,
            },
            durationMs: 200,
            metrics: [
                {
                    name: 'skipped_metric',
                    state: 'NotMeasured',
                    value: null,
                    numerator: null,
                    denominator: null,
                    formula: 'n/a',
                    notes: 'Ollama skipped',
                },
            ],
            cases: [],
        },
    ],
    failures: [],
    skipped: [],
    limitations: ['Synthetic dataset only.'],
};

describe('EvaluationCenterView', () => {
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

    const q = (id: string): HTMLElement | null => container.querySelector(`[data-testid="${id}"]`);

    it('renders reports, preserves NotMeasured metric state, and compares compatible runs', async () => {
        const mockService = {
            listReports: jest.fn().mockResolvedValue(listCompatible),
            getReport: jest.fn().mockResolvedValue(sampleDetail),
        } as unknown as EvaluationReportsService;

        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <EvaluationCenterView onNavigateToChat={jest.fn()} service={mockService} />
                </FluentProvider>,
            );
            for (let i = 0; i < 5; i++) {
                await Promise.resolve();
            }
        });

        expect(q('eval-report-detail')?.textContent).toContain('NotMeasured');
        expect(q('eval-compatibility-badge')?.textContent).toContain('Compatible Datasets');
        expect(q('eval-pass-rate-delta')?.textContent).toContain('25.0');
    }, 15000);

    it('flags incompatible reports and suppresses pass-rate delta', async () => {
        const incompatible: EvaluationReportListResponse = {
            ...listCompatible,
            reports: [
                listCompatible.reports[0],
                {
                    ...listCompatible.reports[1],
                    datasetVersions: { 'threat-intel-graded-v2.json': '2.0.0' },
                },
            ],
        };
        const mockService = {
            listReports: jest.fn().mockResolvedValue(incompatible),
            getReport: jest.fn().mockResolvedValue(sampleDetail),
        } as unknown as EvaluationReportsService;

        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <EvaluationCenterView onNavigateToChat={jest.fn()} service={mockService} />
                </FluentProvider>,
            );
            for (let i = 0; i < 5; i++) {
                await Promise.resolve();
            }
        });

        expect(q('eval-compatibility-badge')?.textContent).toContain('Incompatible');
        expect(q('eval-incompatible-warning')).not.toBeNull();
        expect(q('eval-pass-rate-delta')).toBeNull();
        expect(q('eval-case-diff')).toBeNull();
    }, 15000);

    it('classifies newly failing, fixed, unchanged, skipped-changed, and missing cases accurately', async () => {
        const makeReport = (runId: string, cases: Array<{ caseId: string; passed: boolean; skipped: boolean }>): UnifiedEvaluationReport => ({
            ...sampleDetail,
            runId,
            suites: [
                {
                    ...sampleDetail.suites[0],
                    cases: cases.map((c) => ({
                        caseId: c.caseId,
                        suiteId: 'threat-intel',
                        passed: c.passed,
                        skipped: c.skipped,
                        skipReason: c.skipped ? 'Disabled' : null,
                        durationMs: 1.5,
                        expectedSummary: 'exp',
                        actualSummary: 'act',
                        diagnosticMessage: null,
                    })),
                },
            ],
        });

        const baseline = makeReport('run-a', [
            { caseId: 'c-new-fail', passed: true, skipped: false },
            { caseId: 'c-fixed', passed: false, skipped: false },
            { caseId: 'c-unchanged', passed: true, skipped: false },
            { caseId: 'c-now-skipped', passed: true, skipped: false },
            { caseId: 'c-only-left', passed: true, skipped: false },
        ]);
        const candidate = makeReport('run-b', [
            { caseId: 'c-new-fail', passed: false, skipped: false },
            { caseId: 'c-fixed', passed: true, skipped: false },
            { caseId: 'c-unchanged', passed: true, skipped: false },
            { caseId: 'c-now-skipped', passed: false, skipped: true },
            { caseId: 'c-only-right', passed: true, skipped: false },
        ]);

        const mockService = {
            listReports: jest.fn().mockResolvedValue(listCompatible),
            getReport: jest.fn().mockImplementation((id: string) =>
                Promise.resolve(id.includes('080000') ? baseline : candidate),
            ),
        } as unknown as EvaluationReportsService;

        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <EvaluationCenterView onNavigateToChat={jest.fn()} service={mockService} />
                </FluentProvider>,
            );
            for (let i = 0; i < 8; i++) {
                await Promise.resolve();
            }
        });

        const diffText = q('eval-case-diff')?.textContent ?? '';
        expect(diffText).toContain('1 newly failing');
        expect(diffText).toContain('1 fixed');
        expect(diffText).toContain('1 unchanged');
        expect(diffText).toContain('1 skip-state changed');
        expect(diffText).toContain('2 missing from one report');
    }, 15000);
});

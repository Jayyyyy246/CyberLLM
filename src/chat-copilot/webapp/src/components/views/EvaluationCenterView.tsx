// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { useMsal } from '@azure/msal-react';
import { Badge, Button, Spinner, makeStyles, shorthands } from '@fluentui/react-components';
import { ArrowLeft20Regular, ArrowSync20Regular, ChartMultiple20Regular, Warning20Regular } from '@fluentui/react-icons';
import * as React from 'react';
import { AuthHelper } from '../../libs/auth/AuthHelper';
import {
    EvaluationReportSummary,
    MetricValue,
    UnifiedEvaluationReport,
} from '../../libs/models/EvaluationReports';
import { EvaluationReportsService, EvaluationReportsServiceError } from '../../libs/services/EvaluationReportsService';

const useClasses = makeStyles({
    shell: {
        display: 'flex',
        flexDirection: 'column',
        height: '100%',
        width: '100%',
        backgroundColor: '#0a0b10',
        color: '#f4f5fb',
        overflowY: 'auto',
        ...shorthands.padding('22px', '28px', '32px', '28px'),
        boxSizing: 'border-box',
        ...shorthands.gap('16px'),
        backgroundImage:
            'radial-gradient(ellipse 60% 42% at 80% 0%, rgba(139, 92, 246, 0.20), transparent 65%), radial-gradient(ellipse 40% 30% at 15% 6%, rgba(244, 114, 182, 0.08), transparent 60%)',
    },
    header: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'flex-start',
        flexWrap: 'wrap',
        ...shorthands.gap('12px'),
    },
    pageTitle: {
        fontSize: '22px',
        fontWeight: 700,
        color: '#f5f7fc',
        ...shorthands.margin(0),
    },
    subtitle: {
        fontSize: '13px',
        color: '#95a0b8',
        ...shorthands.margin('4px', '0', '0', '0'),
    },
    panel: {
        backgroundColor: 'rgba(18, 20, 32, 0.86)',
        ...shorthands.border('1px', 'solid', 'rgba(167, 139, 250, 0.24)'),
        ...shorthands.borderRadius('14px'),
        ...shorthands.padding('16px', '18px'),
        boxShadow: '0 0 28px rgba(109, 40, 217, 0.12)',
    },
    panelTitle: {
        fontSize: '14.5px',
        fontWeight: 600,
        color: '#eef2fb',
        ...shorthands.margin('0', '0', '10px', '0'),
    },
    secondaryButton: {
        backgroundColor: '#192133',
        color: '#dce3f2',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ':hover': {
            backgroundColor: '#222c44',
            color: '#ffffff',
        },
    },
    reportRow: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
        ...shorthands.padding('10px', '12px'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.border('1px', 'solid', '#242e47'),
        backgroundColor: '#0e131f',
        marginBottom: '8px',
        cursor: 'pointer',
        width: '100%',
        textAlign: 'left',
        color: '#e5e9f2',
        ':hover': {
            ...shorthands.borderColor('#7c5cff'),
        },
    },
    reportRowSelected: {
        ...shorthands.borderColor('#7c5cff'),
        backgroundColor: 'rgba(124, 92, 255, 0.12)',
    },
    mono: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '11.5px',
        color: '#a8b7d8',
    },
    grid4: {
        display: 'grid',
        gridTemplateColumns: 'repeat(4, minmax(0, 1fr))',
        ...shorthands.gap('10px'),
        marginBottom: '12px',
        '@media (max-width: 744px)': {
            gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
        },
    },
    statCard: {
        backgroundColor: '#0e131f',
        ...shorthands.border('1px', 'solid', '#212b40'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('10px', '12px'),
    },
    statLabel: {
        fontSize: '11px',
        color: '#8f9bb4',
        textTransform: 'uppercase',
    },
    statValue: {
        fontSize: '20px',
        fontWeight: 700,
        color: '#f3f6fc',
        marginTop: '4px',
    },
    suiteCard: {
        backgroundColor: '#0e131f',
        ...shorthands.border('1px', 'solid', '#242e47'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('12px'),
        marginBottom: '10px',
    },
    list: {
        ...shorthands.margin('6px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12px',
        color: '#b8c3da',
        lineHeight: '18px',
    },
    errorBanner: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('8px'),
        ...shorthands.padding('10px', '12px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(239, 68, 68, 0.12)',
        ...shorthands.border('1px', 'solid', 'rgba(248, 113, 113, 0.45)'),
        color: '#fecaca',
        fontSize: '13px',
    },
    warningBanner: {
        ...shorthands.padding('10px', '12px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(245, 158, 11, 0.12)',
        ...shorthands.border('1px', 'solid', 'rgba(251, 191, 36, 0.4)'),
        color: '#fde68a',
        fontSize: '12.5px',
        marginTop: '8px',
    },
    select: {
        backgroundColor: '#0b0f18',
        color: '#e5e9f2',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ...shorthands.borderRadius('6px'),
        ...shorthands.padding('6px', '10px'),
        fontSize: '12.5px',
    },
});

const formatMetric = (metric: MetricValue): string => {
    if (metric.state !== 'Measured' || metric.value === null) {
        return metric.state;
    }
    return `${(metric.value * 100).toFixed(1)}%`;
};

const mapsEqual = (a: Record<string, string>, b: Record<string, string>): boolean => {
    const keysA = Object.keys(a).sort();
    const keysB = Object.keys(b).sort();
    if (keysA.length !== keysB.length) {
        return false;
    }
    return keysA.every((k, i) => k === keysB[i] && a[k] === b[k]);
};

export interface IEvaluationCenterViewProps {
    onNavigateToChat: () => void;
    service?: EvaluationReportsService;
}

export const EvaluationCenterView: React.FC<IEvaluationCenterViewProps> = ({
    onNavigateToChat,
    service: injectedService,
}) => {
    const classes = useClasses();
    const { instance, inProgress } = useMsal();
    const service = React.useMemo(() => injectedService ?? new EvaluationReportsService(), [injectedService]);

    const [reports, setReports] = React.useState<EvaluationReportSummary[]>([]);
    const [warnings, setWarnings] = React.useState<string[]>([]);
    const [selectedReport, setSelectedReport] = React.useState<UnifiedEvaluationReport | null>(null);
    const [selectedId, setSelectedId] = React.useState<string | null>(null);
    const [compareLeftId, setCompareLeftId] = React.useState<string>('');
    const [compareRightId, setCompareRightId] = React.useState<string>('');
    const [compareLeftDetail, setCompareLeftDetail] = React.useState<UnifiedEvaluationReport | null>(null);
    const [compareRightDetail, setCompareRightDetail] = React.useState<UnifiedEvaluationReport | null>(null);
    const [expandedSuites, setExpandedSuites] = React.useState<Record<string, boolean>>({});
    const [isLoading, setIsLoading] = React.useState(false);
    const [error, setError] = React.useState<string | null>(null);

    const loadList = React.useCallback(async () => {
        setIsLoading(true);
        setError(null);
        try {
            let token: string | undefined;
            if (AuthHelper.isAuthAAD()) {
                token = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
            }
            const res = await service.listReports(1, 20, token);
            setReports(res.reports);
            setWarnings(res.warnings);
            if (res.reports.length > 0) {
                const firstId = res.reports[0].reportId;
                setSelectedId(firstId);
                setCompareRightId(firstId);
                setCompareLeftId(res.reports.length > 1 ? res.reports[1].reportId : firstId);
                const detail = await service.getReport(firstId, token);
                setSelectedReport(detail);
            }
        } catch (err: unknown) {
            setError(
                err instanceof EvaluationReportsServiceError
                    ? err.message
                    : 'Unable to load evaluation reports.',
            );
        } finally {
            setIsLoading(false);
        }
    }, [instance, inProgress, service]);

    React.useEffect(() => {
        void loadList();
    }, [loadList]);

    const handleSelectReport = React.useCallback(
        async (reportId: string) => {
            setSelectedId(reportId);
            setError(null);
            try {
                let token: string | undefined;
                if (AuthHelper.isAuthAAD()) {
                    token = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
                }
                const detail = await service.getReport(reportId, token);
                setSelectedReport(detail);
            } catch (err: unknown) {
                setError(
                    err instanceof EvaluationReportsServiceError
                        ? err.message
                        : `Unable to load report '${reportId}'.`,
                );
            }
        },
        [instance, inProgress, service],
    );

    React.useEffect(() => {
        if (!compareLeftId || !compareRightId) {
            return;
        }
        const state = { cancelled: false };
        void (async () => {
            try {
                let token: string | undefined;
                if (AuthHelper.isAuthAAD()) {
                    token = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
                }
                const [left, right] = await Promise.all([
                    service.getReport(compareLeftId, token),
                    service.getReport(compareRightId, token),
                ]);
                if (!state.cancelled) {
                    setCompareLeftDetail(left);
                    setCompareRightDetail(right);
                }
            } catch {
                if (!state.cancelled) {
                    setCompareLeftDetail(null);
                    setCompareRightDetail(null);
                }
            }
        })();
        return () => {
            state.cancelled = true;
        };
    }, [compareLeftId, compareRightId, instance, inProgress, service]);

    const caseDiff = React.useMemo(() => {
        if (!compareLeftDetail || !compareRightDetail) {
            return null;
        }
        const leftMap = new Map<string, { passed: boolean; skipped: boolean }>();
        const rightMap = new Map<string, { passed: boolean; skipped: boolean }>();
        for (const s of compareLeftDetail.suites) {
            for (const c of s.cases) {
                leftMap.set(`${s.suiteId}:${c.caseId}`, { passed: c.passed, skipped: c.skipped });
            }
        }
        for (const s of compareRightDetail.suites) {
            for (const c of s.cases) {
                rightMap.set(`${s.suiteId}:${c.caseId}`, { passed: c.passed, skipped: c.skipped });
            }
        }
        const newlyFailing: string[] = [];
        const fixed: string[] = [];
        const unchanged: string[] = [];
        const missing: string[] = [];
        const skippedChanged: string[] = [];
        const allKeys = new Set<string>([...leftMap.keys(), ...rightMap.keys()]);
        for (const key of allKeys) {
            const l = leftMap.get(key);
            const r = rightMap.get(key);
            if (!l || !r) {
                missing.push(key);
            } else if (l.skipped !== r.skipped) {
                // Skipped cases must never be classified as passes or unchanged.
                skippedChanged.push(key);
            } else if (l.skipped && r.skipped) {
                unchanged.push(key);
            } else if (l.passed && !r.passed) {
                newlyFailing.push(key);
            } else if (!l.passed && r.passed) {
                fixed.push(key);
            } else {
                unchanged.push(key);
            }
        }
        return { newlyFailing, fixed, unchanged, missing, skippedChanged };
    }, [compareLeftDetail, compareRightDetail]);

    const leftSummary = reports.find((r) => r.reportId === compareLeftId) ?? null;
    const rightSummary = reports.find((r) => r.reportId === compareRightId) ?? null;
    const areCompatible =
        leftSummary !== null &&
        rightSummary !== null &&
        leftSummary.schemaVersion === rightSummary.schemaVersion &&
        mapsEqual(leftSummary.datasetVersions, rightSummary.datasetVersions) &&
        mapsEqual(leftSummary.catalogueVersions, rightSummary.catalogueVersions);

    return (
        <div className={classes.shell} data-testid="evaluation-center-view">
            <header className={classes.header}>
                <div>
                    <h1 className={classes.pageTitle}>
                        <ChartMultiple20Regular
                            aria-hidden="true"
                            style={{ marginRight: '8px', verticalAlign: 'middle' }}
                        />
                        Evaluation Center
                    </h1>
                    <p className={classes.subtitle}>
                        Read-only viewer and comparator for historical Unified Evaluation Engine reports.
                    </p>
                </div>
                <div style={{ display: 'flex', gap: '8px' }}>
                    <Button
                        className={classes.secondaryButton}
                        icon={<ArrowSync20Regular />}
                        onClick={() => {
                            void loadList();
                        }}
                        disabled={isLoading}
                    >
                        Refresh
                    </Button>
                    <Button
                        className={classes.secondaryButton}
                        icon={<ArrowLeft20Regular />}
                        onClick={onNavigateToChat}
                    >
                        Back to Chat
                    </Button>
                </div>
            </header>

            {error && (
                <div className={classes.errorBanner} role="alert" data-testid="eval-error-banner">
                    <Warning20Regular aria-hidden="true" />
                    <span>{error}</span>
                </div>
            )}

            {isLoading && <Spinner label="Loading evaluation reports..." />}

            {warnings.length > 0 && (
                <div className={classes.warningBanner}>
                    {warnings.map((w, i) => (
                        <div key={i}>{w}</div>
                    ))}
                </div>
            )}

            <section className={classes.panel} data-testid="eval-reports-list">
                <h2 className={classes.panelTitle}>Historical Reports ({reports.length})</h2>
                {reports.length === 0 ? (
                    <p className={classes.subtitle}>No unified evaluation reports found.</p>
                ) : (
                    reports.map((r) => (
                        <button
                            key={r.reportId}
                            type="button"
                            className={`${classes.reportRow} ${
                                selectedId === r.reportId ? classes.reportRowSelected : ''
                            }`}
                            onClick={() => {
                                void handleSelectReport(r.reportId);
                            }}
                            data-testid={`eval-report-row-${r.reportId}`}
                        >
                            <div>
                                <div className={classes.mono}>{r.reportId}</div>
                                <div className={classes.subtitle}>
                                    {r.startedAtUtc ?? 'Unknown time'} · {r.totalDurationMs.toFixed(0)} ms
                                    {r.gitCommit ? ` · commit ${r.gitCommit}` : ''}
                                </div>
                            </div>
                            <div style={{ display: 'flex', gap: '6px', flexWrap: 'wrap' }}>
                                <Badge appearance="outline">
                                    {r.liveInferenceEnabled ? 'LiveOllama' : 'Deterministic'}
                                </Badge>
                                <Badge appearance="outline">
                                    {r.overallPassRateState === 'Measured' && r.overallPassRate !== null
                                        ? `${(r.overallPassRate * 100).toFixed(1)}%`
                                        : r.overallPassRateState}
                                </Badge>
                            </div>
                        </button>
                    ))
                )}
            </section>

            {reports.length >= 2 && leftSummary && rightSummary && (
                <section className={classes.panel} data-testid="eval-comparison-panel">
                    <h2 className={classes.panelTitle}>Run Comparison</h2>
                    <div style={{ display: 'flex', gap: '10px', flexWrap: 'wrap', marginBottom: '12px' }}>
                        <label>
                            Baseline:{' '}
                            <select
                                className={classes.select}
                                value={compareLeftId}
                                onChange={(e) => {
                                    setCompareLeftId(e.target.value);
                                }}
                                data-testid="eval-compare-left"
                            >
                                {reports.map((r) => (
                                    <option key={r.reportId} value={r.reportId}>
                                        {r.reportId}
                                    </option>
                                ))}
                            </select>
                        </label>
                        <label>
                            Candidate:{' '}
                            <select
                                className={classes.select}
                                value={compareRightId}
                                onChange={(e) => {
                                    setCompareRightId(e.target.value);
                                }}
                                data-testid="eval-compare-right"
                            >
                                {reports.map((r) => (
                                    <option key={r.reportId} value={r.reportId}>
                                        {r.reportId}
                                    </option>
                                ))}
                            </select>
                        </label>
                        <Badge appearance="outline" data-testid="eval-compatibility-badge">
                            {areCompatible ? 'Compatible Datasets' : 'Incompatible Datasets / Versions'}
                        </Badge>
                    </div>

                    {!areCompatible && (
                        <div className={classes.warningBanner} data-testid="eval-incompatible-warning">
                            Selected reports differ in schema, dataset versions, or catalogue versions. Pass-rate deltas
                            are suppressed so incompatible runs are not treated as equivalent.
                        </div>
                    )}

                    <ul className={classes.list}>
                        <li>
                            Baseline pass rate:{' '}
                            {leftSummary.overallPassRateState === 'Measured' && leftSummary.overallPassRate !== null
                                ? `${(leftSummary.overallPassRate * 100).toFixed(1)}%`
                                : leftSummary.overallPassRateState}{' '}
                            ({leftSummary.passedCases}/{leftSummary.totalCases - leftSummary.skippedCases} executed,{' '}
                            {leftSummary.skippedCases} skipped, {leftSummary.totalDurationMs.toFixed(0)} ms)
                        </li>
                        <li>
                            Candidate pass rate:{' '}
                            {rightSummary.overallPassRateState === 'Measured' &&
                            rightSummary.overallPassRate !== null
                                ? `${(rightSummary.overallPassRate * 100).toFixed(1)}%`
                                : rightSummary.overallPassRateState}{' '}
                            ({rightSummary.passedCases}/{rightSummary.totalCases - rightSummary.skippedCases} executed,{' '}
                            {rightSummary.skippedCases} skipped, {rightSummary.totalDurationMs.toFixed(0)} ms)
                        </li>
                        {areCompatible &&
                            leftSummary.overallPassRateState === 'Measured' &&
                            rightSummary.overallPassRateState === 'Measured' &&
                            leftSummary.overallPassRate !== null &&
                            rightSummary.overallPassRate !== null && (
                                <li data-testid="eval-pass-rate-delta">
                                    Delta:{' '}
                                    {((rightSummary.overallPassRate - leftSummary.overallPassRate) * 100).toFixed(1)}{' '}
                                    percentage points
                                </li>
                            )}
                        {areCompatible && caseDiff && (
                            <li data-testid="eval-case-diff">
                                Case diff: {caseDiff.newlyFailing.length} newly failing · {caseDiff.fixed.length} fixed
                                · {caseDiff.unchanged.length} unchanged · {caseDiff.skippedChanged.length} skip-state
                                changed · {caseDiff.missing.length} missing from one report
                            </li>
                        )}
                    </ul>
                </section>
            )}

            {selectedReport && (
                <section className={classes.panel} data-testid="eval-report-detail">
                    <h2 className={classes.panelTitle}>
                        Report Details — <span className={classes.mono}>{selectedReport.runId}</span>
                    </h2>
                    <div className={classes.grid4}>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Total Cases</div>
                            <div className={classes.statValue}>{selectedReport.summary.totalCases}</div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Passed</div>
                            <div className={classes.statValue}>{selectedReport.summary.passedCases}</div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Failed</div>
                            <div className={classes.statValue}>{selectedReport.summary.failedCases}</div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Skipped</div>
                            <div className={classes.statValue}>{selectedReport.summary.skippedCases}</div>
                        </div>
                    </div>

                    <p className={classes.subtitle}>
                        Schema v{selectedReport.schemaVersion} · Chat: {selectedReport.modelConfiguration.chatModel} ·
                        Embeddings: {selectedReport.modelConfiguration.embeddingModel} (
                        {selectedReport.modelConfiguration.embeddingDimensions}d) ·{' '}
                        {selectedReport.runtimeEnvironment.frameworkDescription}
                    </p>

                    <div style={{ marginTop: '12px' }}>
                        <h3 className={classes.panelTitle}>Suites ({selectedReport.suites.length})</h3>
                        {selectedReport.suites.map((suite) => (
                            <div key={suite.suiteId} className={classes.suiteCard}>
                                <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: '8px' }}>
                                    <strong>
                                        {suite.suiteName} ({suite.executionMode})
                                    </strong>
                                    <Badge appearance="outline">{formatMetric(suite.passRate)}</Badge>
                                </div>
                                <div className={classes.subtitle}>
                                    Dataset: {suite.datasetFile} v{suite.datasetVersion} · {suite.passedCases} passed /{' '}
                                    {suite.failedCases} failed / {suite.skippedCases} skipped
                                </div>
                                {suite.metrics.length > 0 && (
                                    <ul className={classes.list}>
                                        {suite.metrics.map((m) => (
                                            <li key={m.name}>
                                                <strong>{m.name}</strong>: {formatMetric(m)}{' '}
                                                <span className={classes.mono}>({m.formula})</span>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                                {suite.cases.length > 0 && (
                                    <div style={{ marginTop: '8px' }}>
                                        <Button
                                            size="small"
                                            className={classes.secondaryButton}
                                            onClick={() => {
                                                setExpandedSuites((prev) => ({
                                                    ...prev,
                                                    [suite.suiteId]: !prev[suite.suiteId],
                                                }));
                                            }}
                                            data-testid={`toggle-suite-cases-${suite.suiteId}`}
                                        >
                                            {expandedSuites[suite.suiteId]
                                                ? `Hide Cases (${suite.cases.length})`
                                                : `Show Cases (${suite.cases.length})`}
                                        </Button>
                                        {expandedSuites[suite.suiteId] && (
                                            <ul className={classes.list} data-testid={`suite-cases-${suite.suiteId}`}>
                                                {suite.cases.map((c) => (
                                                    <li key={c.caseId}>
                                                        <span className={classes.mono}>{c.caseId}</span> —{' '}
                                                        <strong>
                                                            {c.skipped ? 'SKIPPED' : c.passed ? 'PASS' : 'FAIL'}
                                                        </strong>{' '}
                                                        ({c.durationMs.toFixed(1)} ms)
                                                        {c.actualSummary ? ` | Actual: ${c.actualSummary}` : ''}
                                                        {c.skipReason ? ` | Reason: ${c.skipReason}` : ''}
                                                        {c.diagnosticMessage ? ` | Note: ${c.diagnosticMessage}` : ''}
                                                    </li>
                                                ))}
                                            </ul>
                                        )}
                                    </div>
                                )}
                            </div>
                        ))}
                    </div>

                    {selectedReport.limitations.length > 0 && (
                        <div style={{ marginTop: '12px' }}>
                            <h3 className={classes.panelTitle}>Limitations</h3>
                            <ul className={classes.list}>
                                {selectedReport.limitations.map((lim, i) => (
                                    <li key={i}>{lim}</li>
                                ))}
                            </ul>
                        </div>
                    )}
                </section>
            )}
        </div>
    );
};

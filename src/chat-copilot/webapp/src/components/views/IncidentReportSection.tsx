// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { useMsal } from '@azure/msal-react';
import { Badge, Button, Spinner, makeStyles, shorthands } from '@fluentui/react-components';
import {
    DocumentArrowDown20Regular,
    DocumentText20Regular,
    ShieldTask20Regular,
    Warning20Regular,
} from '@fluentui/react-icons';
import * as React from 'react';
import { AuthHelper } from '../../libs/auth/AuthHelper';
import { IncidentReport } from '../../libs/models/IncidentReport';
import { LogAnalysisReport } from '../../libs/models/LogAnalysis';
import { IncidentReportService, IncidentReportServiceError } from '../../libs/services/IncidentReportService';

const useClasses = makeStyles({
    panel: {
        backgroundColor: 'rgba(19, 24, 36, 0.88)',
        ...shorthands.border('1px', 'solid', '#232c42'),
        ...shorthands.borderRadius('12px'),
        ...shorthands.padding('18px'),
    },
    header: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('10px'),
        marginBottom: '12px',
    },
    titleRow: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('8px'),
    },
    panelTitle: {
        fontSize: '15px',
        fontWeight: 700,
        color: '#f3f6fc',
        ...shorthands.margin(0),
    },
    subtitle: {
        fontSize: '12.5px',
        color: '#95a0b8',
        ...shorthands.margin('2px', '0', '12px', '0'),
    },
    controlsRow: {
        display: 'grid',
        gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
        ...shorthands.gap('10px'),
        marginBottom: '12px',
        '@media (max-width: 744px)': {
            gridTemplateColumns: 'minmax(0, 1fr)',
        },
    },
    fieldLabel: {
        display: 'block',
        fontSize: '11.5px',
        color: '#9aa7c2',
        marginBottom: '4px',
    },
    textInput: {
        width: '100%',
        backgroundColor: '#0b0f18',
        color: '#e5e9f2',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('8px', '10px'),
        fontSize: '13px',
        boxSizing: 'border-box',
        ':focus': {
            ...shorthands.borderColor('#7c5cff'),
            ...shorthands.outline('2px', 'solid', 'rgba(124, 92, 255, 0.35)'),
        },
    },
    buttonGroup: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
        alignItems: 'center',
    },
    generateButton: {
        backgroundColor: '#4f8cff',
        color: '#ffffff',
        ':hover': {
            backgroundColor: '#6098ff',
            color: '#ffffff',
        },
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
    errorBanner: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('8px'),
        marginTop: '12px',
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
        marginTop: '12px',
    },
    reportContainer: {
        marginTop: '16px',
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('14px'),
    },
    subPanel: {
        backgroundColor: '#0e131f',
        ...shorthands.border('1px', 'solid', '#212b40'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.padding('14px'),
    },
    subTitle: {
        fontSize: '13.5px',
        fontWeight: 600,
        color: '#f1f5fb',
        ...shorthands.margin('0', '0', '8px', '0'),
    },
    metaGrid: {
        display: 'grid',
        gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
        ...shorthands.gap('10px'),
        marginBottom: '10px',
        '@media (max-width: 744px)': {
            gridTemplateColumns: 'minmax(0, 1fr)',
        },
    },
    metaItem: {
        fontSize: '12px',
        color: '#b8c3da',
    },
    splitGrid: {
        display: 'grid',
        gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
        ...shorthands.gap('12px'),
        '@media (max-width: 960px)': {
            gridTemplateColumns: 'minmax(0, 1fr)',
        },
    },
    bodyText: {
        fontSize: '12.5px',
        color: '#cbd5e8',
        lineHeight: '19px',
        ...shorthands.margin('0', '0', '6px', '0'),
    },
    list: {
        ...shorthands.margin('4px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12.5px',
        color: '#c7d2e6',
        lineHeight: '19px',
    },
    mono: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '11.5px',
        color: '#9fb4dc',
    },
    hypothesisCard: {
        ...shorthands.padding('10px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(245, 158, 11, 0.08)',
        ...shorthands.border('1px', 'solid', 'rgba(251, 191, 36, 0.3)'),
        marginBottom: '8px',
    },
    factCard: {
        ...shorthands.padding('10px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(52, 211, 153, 0.08)',
        ...shorthands.border('1px', 'solid', 'rgba(52, 211, 153, 0.3)'),
        marginBottom: '8px',
    },
    conclusionBox: {
        ...shorthands.padding('12px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(79, 140, 255, 0.08)',
        ...shorthands.border('1px', 'solid', 'rgba(79, 140, 255, 0.35)'),
        fontSize: '13px',
        color: '#e2e9f7',
        lineHeight: '20px',
    },
});

export interface IIncidentReportSectionProps {
    analysisReport: LogAnalysisReport;
    service?: IncidentReportService;
}

const triggerDownload = (content: string, mimeType: string, filename: string): void => {
    const blob = new Blob([content], { type: mimeType });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = filename;
    document.body.appendChild(anchor);
    anchor.click();
    document.body.removeChild(anchor);
    URL.revokeObjectURL(url);
};

export const IncidentReportSection: React.FC<IIncidentReportSectionProps> = ({
    analysisReport,
    service: injectedService,
}) => {
    const classes = useClasses();
    const { instance, inProgress } = useMsal();
    const service = React.useMemo(() => injectedService ?? new IncidentReportService(), [injectedService]);

    const [incidentTitle, setIncidentTitle] = React.useState('');
    const [analysisScope, setAnalysisScope] = React.useState('');
    const [report, setReport] = React.useState<IncidentReport | null>(null);
    const [isGenerating, setIsGenerating] = React.useState(false);
    const [error, setError] = React.useState<string | null>(null);

    // Clear generated report whenever the upstream analysis changes.
    React.useEffect(() => {
        setReport(null);
        setError(null);
    }, [analysisReport]);

    const handleGenerate = React.useCallback(async () => {
        if (isGenerating) {
            return;
        }

        setIsGenerating(true);
        setError(null);

        try {
            let accessToken: string | undefined;
            if (AuthHelper.isAuthAAD()) {
                accessToken = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
            }
            const generated = await service.generateReport(
                {
                    analysisReport,
                    incidentTitle: incidentTitle.trim() || undefined,
                    analysisScope: analysisScope.trim() || undefined,
                },
                accessToken,
            );
            setReport(generated);
        } catch (err: unknown) {
            if (err instanceof IncidentReportServiceError) {
                setError(err.message);
            } else {
                setError('An unexpected error occurred while generating the incident report.');
            }
        } finally {
            setIsGenerating(false);
        }
    }, [isGenerating, instance, inProgress, service, analysisReport, incidentTitle, analysisScope]);

    const handleExportJson = React.useCallback(() => {
        if (!report) {
            return;
        }
        triggerDownload(
            JSON.stringify(report, null, 2),
            'application/json',
            `${report.reportId.toLowerCase()}.json`,
        );
    }, [report]);

    const handleExportMarkdown = React.useCallback(() => {
        if (!report) {
            return;
        }
        triggerDownload(report.markdownReport, 'text/markdown', `${report.reportId.toLowerCase()}.md`);
    }, [report]);

    return (
        <section className={classes.panel} aria-labelledby="incident-report-heading" data-testid="incident-report-section">
            <div className={classes.header}>
                <div className={classes.titleRow}>
                    <ShieldTask20Regular aria-hidden="true" />
                    <h2 id="incident-report-heading" className={classes.panelTitle}>
                        Incident Response Report Builder
                    </h2>
                </div>
                <div className={classes.buttonGroup}>
                    {report && (
                        <>
                            <Button
                                className={classes.secondaryButton}
                                size="small"
                                icon={<DocumentArrowDown20Regular />}
                                onClick={handleExportJson}
                                data-testid="ir-export-json-button"
                            >
                                Export JSON
                            </Button>
                            <Button
                                className={classes.secondaryButton}
                                size="small"
                                icon={<DocumentText20Regular />}
                                onClick={handleExportMarkdown}
                                data-testid="ir-export-markdown-button"
                            >
                                Export Markdown
                            </Button>
                        </>
                    )}
                    <Button
                        className={classes.generateButton}
                        appearance="primary"
                        size="small"
                        icon={isGenerating ? <Spinner size="tiny" /> : <ShieldTask20Regular />}
                        onClick={() => {
                            void handleGenerate();
                        }}
                        disabled={isGenerating}
                        data-testid="generate-incident-report-button"
                    >
                        {isGenerating ? 'Generating...' : 'Generate Report'}
                    </Button>
                </div>
            </div>

            <p className={classes.subtitle}>
                Deterministically transforms the verified log analysis above into a structured, read-only incident
                report separating confirmed facts from unconfirmed hypotheses.
            </p>

            <div className={classes.controlsRow}>
                <div>
                    <label htmlFor="ir-title-input" className={classes.fieldLabel}>
                        Incident Title (optional)
                    </label>
                    <input
                        id="ir-title-input"
                        type="text"
                        className={classes.textInput}
                        placeholder="Auto-generated from highest finding if blank"
                        value={incidentTitle}
                        onChange={(e) => {
                            setIncidentTitle(e.target.value);
                        }}
                        maxLength={200}
                    />
                </div>
                <div>
                    <label htmlFor="ir-scope-input" className={classes.fieldLabel}>
                        Analysis Scope (optional)
                    </label>
                    <input
                        id="ir-scope-input"
                        type="text"
                        className={classes.textInput}
                        placeholder="Read-only defensive assessment of submitted logs"
                        value={analysisScope}
                        onChange={(e) => {
                            setAnalysisScope(e.target.value);
                        }}
                        maxLength={500}
                    />
                </div>
            </div>

            {error && (
                <div className={classes.errorBanner} role="alert" data-testid="ir-error-banner">
                    <Warning20Regular aria-hidden="true" />
                    <span>{error}</span>
                </div>
            )}

            {report && (
                <div className={classes.reportContainer} data-testid="incident-report-preview">
                    <div className={classes.subPanel}>
                        <h3 className={classes.subTitle}>{report.incidentTitle}</h3>
                        <div className={classes.metaGrid}>
                            <div className={classes.metaItem}>
                                <strong>Report ID:</strong> <span className={classes.mono}>{report.reportId}</span>
                            </div>
                            <div className={classes.metaItem}>
                                <strong>Created (UTC):</strong>{' '}
                                <span className={classes.mono}>{report.createdAtUtc}</span>
                            </div>
                            <div className={classes.metaItem}>
                                <strong>Highest Severity:</strong>{' '}
                                <Badge appearance="outline">{report.highestObservedSeverity ?? 'None'}</Badge>
                            </div>
                            <div className={classes.metaItem}>
                                <strong>Analyzed Records:</strong> {report.totalAnalyzedRecords}
                            </div>
                            <div className={classes.metaItem}>
                                <strong>Findings:</strong> {report.findingCount}
                            </div>
                            <div className={classes.metaItem}>
                                <strong>Mode:</strong> Read-only
                            </div>
                        </div>
                        <p className={classes.bodyText}>
                            <strong>Scope:</strong> {report.analysisScope}
                        </p>
                        <p className={classes.bodyText}>
                            <strong>Executive Summary:</strong> {report.executiveSummary}
                        </p>
                        <p className={classes.bodyText}>
                            <strong>Overall Assessment:</strong> {report.overallAssessment}
                        </p>

                        {report.evidenceIntegrityWarnings.length > 0 && (
                            <div className={classes.warningBanner} data-testid="ir-integrity-warnings">
                                <strong>Evidence Integrity Warnings:</strong>
                                <ul className={classes.list}>
                                    {report.evidenceIntegrityWarnings.map((w, idx) => (
                                        <li key={idx}>{w}</li>
                                    ))}
                                </ul>
                            </div>
                        )}
                    </div>

                    <div className={classes.splitGrid}>
                        <div className={classes.subPanel} data-testid="ir-confirmed-facts">
                            <h3 className={classes.subTitle}>Confirmed Facts ({report.confirmedFacts.length})</h3>
                            {report.confirmedFacts.map((fact) => (
                                <div key={fact.factId} className={classes.factCard}>
                                    <div className={classes.mono}>{fact.factId}</div>
                                    <p className={classes.bodyText}>{fact.statement}</p>
                                    {fact.supportingRecordIds.length > 0 && (
                                        <div className={classes.mono}>
                                            Records: {fact.supportingRecordIds.join(', ')}
                                        </div>
                                    )}
                                </div>
                            ))}
                        </div>

                        <div className={classes.subPanel} data-testid="ir-hypotheses">
                            <h3 className={classes.subTitle}>
                                Hypotheses — Unconfirmed ({report.hypotheses.length})
                            </h3>
                            {report.hypotheses.length === 0 ? (
                                <p className={classes.bodyText}>
                                    No interpretive hypotheses generated from available findings.
                                </p>
                            ) : (
                                report.hypotheses.map((hyp) => (
                                    <div key={hyp.hypothesisId} className={classes.hypothesisCard}>
                                        <div className={classes.mono}>
                                            {hyp.hypothesisId} · Unconfirmed
                                        </div>
                                        <p className={classes.bodyText}>{hyp.statement}</p>
                                        <div className={classes.mono}>
                                            Motivating records: {hyp.motivatingRecordIds.join(', ') || 'None'}
                                        </div>
                                        {hyp.requiredAdditionalEvidence.length > 0 && (
                                            <ul className={classes.list}>
                                                {hyp.requiredAdditionalEvidence.map((item, idx) => (
                                                    <li key={idx}>{item}</li>
                                                ))}
                                            </ul>
                                        )}
                                    </div>
                                ))
                            )}
                        </div>
                    </div>

                    <div className={classes.splitGrid}>
                        <div className={classes.subPanel}>
                            <h3 className={classes.subTitle}>Investigation Recommendations</h3>
                            <ul className={classes.list}>
                                {report.recommendedInvestigationSteps.map((step, idx) => (
                                    <li key={idx}>{step}</li>
                                ))}
                            </ul>
                        </div>
                        <div className={classes.subPanel}>
                            <h3 className={classes.subTitle}>Unresolved Questions &amp; Evidence Gaps</h3>
                            <ul className={classes.list}>
                                {report.unresolvedQuestions.map((q, idx) => (
                                    <li key={`q-${idx}`}>{q}</li>
                                ))}
                                {report.evidenceGaps.map((g, idx) => (
                                    <li key={`g-${idx}`}>{g}</li>
                                ))}
                            </ul>
                        </div>
                    </div>

                    <div className={classes.subPanel}>
                        <h3 className={classes.subTitle}>Limitations</h3>
                        <ul className={classes.list}>
                            {report.limitations.map((lim, idx) => (
                                <li key={idx}>{lim}</li>
                            ))}
                        </ul>
                    </div>

                    <div className={classes.conclusionBox} data-testid="ir-conclusion">
                        <strong>Conclusion:</strong> {report.conclusion}
                    </div>
                </div>
            )}
        </section>
    );
};

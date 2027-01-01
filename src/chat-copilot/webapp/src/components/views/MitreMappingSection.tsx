// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { useMsal } from '@azure/msal-react';
import { Badge, Button, Spinner, makeStyles, shorthands } from '@fluentui/react-components';
import { Open16Regular, ShieldCheckmark20Regular, Warning20Regular } from '@fluentui/react-icons';
import * as React from 'react';
import { AuthHelper } from '../../libs/auth/AuthHelper';
import { LogAnalysisReport } from '../../libs/models/LogAnalysis';
import { MitreMappingConfidence, MitreMappingResult, MitreTechniqueMapping } from '../../libs/models/MitreMapping';
import { MitreMappingService, MitreMappingServiceError } from '../../libs/services/MitreMappingService';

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
        marginBottom: '10px',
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
        ...shorthands.margin('0', '0', '12px', '0'),
    },
    mapButton: {
        backgroundColor: '#7c5cff',
        color: '#ffffff',
        ':hover': {
            backgroundColor: '#8d72ff',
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
        marginTop: '10px',
    },
    overviewGrid: {
        display: 'grid',
        gridTemplateColumns: 'repeat(4, minmax(0, 1fr))',
        ...shorthands.gap('10px'),
        marginTop: '12px',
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
    sectionBlock: {
        marginTop: '14px',
    },
    subTitle: {
        fontSize: '13.5px',
        fontWeight: 600,
        color: '#eef2fb',
        ...shorthands.margin('0', '0', '8px', '0'),
    },
    mappingCard: {
        backgroundColor: '#0e131f',
        ...shorthands.border('1px', 'solid', '#25314b'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.padding('13px'),
        marginBottom: '10px',
    },
    insufficientCard: {
        backgroundColor: 'rgba(245, 158, 11, 0.06)',
        ...shorthands.border('1px', 'solid', 'rgba(251, 191, 36, 0.35)'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.padding('13px'),
        marginBottom: '10px',
    },
    topRow: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
        marginBottom: '6px',
    },
    mono: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '12px',
        color: '#a8b7d8',
    },
    cardTitle: {
        fontSize: '14px',
        fontWeight: 600,
        color: '#f3f6fc',
        ...shorthands.margin('0', '0', '4px', '0'),
    },
    bodyText: {
        fontSize: '12.5px',
        color: '#b8c3da',
        lineHeight: '18px',
        ...shorthands.margin('0', '0', '4px', '0'),
    },
    list: {
        ...shorthands.margin('4px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12px',
        color: '#aeb9d1',
        lineHeight: '18px',
    },
    link: {
        display: 'inline-flex',
        alignItems: 'center',
        ...shorthands.gap('4px'),
        color: '#7ab0ff',
        fontSize: '12px',
        marginTop: '6px',
        textDecorationLine: 'none',
        ':hover': {
            textDecorationLine: 'underline',
        },
    },
    emptyText: {
        fontSize: '12.5px',
        color: '#8f9bb4',
        ...shorthands.margin(0),
    },
});

const getConfidenceStyle = (confidence: MitreMappingConfidence) => {
    switch (confidence) {
        case 'High':
            return { backgroundColor: 'rgba(52, 211, 153, 0.16)', borderColor: '#34d399', color: '#6ee7b7' };
        case 'Moderate':
            return { backgroundColor: 'rgba(79, 140, 255, 0.16)', borderColor: '#60a5fa', color: '#93c5fd' };
        case 'Low':
            return { backgroundColor: 'rgba(148, 163, 184, 0.16)', borderColor: '#94a3b8', color: '#cbd5e1' };
        case 'InsufficientEvidence':
        default:
            return { backgroundColor: 'rgba(245, 158, 11, 0.16)', borderColor: '#fbbf24', color: '#fcd34d' };
    }
};

export interface IMitreMappingSectionProps {
    analysisReport: LogAnalysisReport;
    service?: MitreMappingService;
}

export const MitreMappingSection: React.FC<IMitreMappingSectionProps> = ({
    analysisReport,
    service: injectedService,
}) => {
    const classes = useClasses();
    const { instance, inProgress } = useMsal();
    const service = React.useMemo(() => injectedService ?? new MitreMappingService(), [injectedService]);

    const [mappingResult, setMappingResult] = React.useState<MitreMappingResult | null>(null);
    const [isMapping, setIsMapping] = React.useState(false);
    const [error, setError] = React.useState<string | null>(null);

    React.useEffect(() => {
        setMappingResult(null);
        setError(null);
    }, [analysisReport]);

    const handleMap = React.useCallback(async () => {
        if (isMapping) {
            return;
        }

        setIsMapping(true);
        setError(null);

        try {
            let accessToken: string | undefined;
            if (AuthHelper.isAuthAAD()) {
                accessToken = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
            }
            const result = await service.mapToMitre({ analysisReport }, accessToken);
            setMappingResult(result);
        } catch (err: unknown) {
            if (err instanceof MitreMappingServiceError) {
                setError(err.message);
            } else {
                setError('An unexpected error occurred while mapping findings to MITRE ATT&CK.');
            }
        } finally {
            setIsMapping(false);
        }
    }, [isMapping, instance, inProgress, service, analysisReport]);

    const renderCard = (mapping: MitreTechniqueMapping, isInsufficient: boolean) => {
        const badgeStyle = getConfidenceStyle(mapping.confidence);
        return (
            <article
                key={mapping.mappingId}
                className={isInsufficient ? classes.insufficientCard : classes.mappingCard}
                data-testid={`mitre-mapping-${mapping.techniqueId}`}
            >
                <div className={classes.topRow}>
                    <span className={classes.mono}>
                        {mapping.mappingId} · {mapping.techniqueId}
                    </span>
                    <Badge appearance="outline" style={badgeStyle}>
                        {mapping.confidence}
                    </Badge>
                </div>
                <div className={classes.cardTitle}>
                    {mapping.techniqueId} — {mapping.techniqueName}
                </div>
                <p className={classes.bodyText}>
                    <strong>Tactic:</strong> {mapping.tactic}
                </p>
                <p className={classes.bodyText}>
                    <strong>Related findings:</strong> {mapping.relatedFindingIds.join(', ') || 'None'}
                </p>
                <p className={classes.bodyText}>
                    <strong>Supporting records:</strong> {mapping.supportingRecordIds.join(', ') || 'None verified'}
                </p>
                <p className={classes.bodyText}>
                    <strong>Rationale:</strong> {mapping.mappingRationale}
                </p>
                <p className={classes.bodyText}>
                    <strong>Evidence sufficiency:</strong> {mapping.evidenceSufficiency}
                </p>
                {mapping.limitations.length > 0 && (
                    <ul className={classes.list}>
                        {mapping.limitations.map((lim, idx) => (
                            <li key={idx}>{lim}</li>
                        ))}
                    </ul>
                )}
                {mapping.referenceUrl.startsWith('https://attack.mitre.org/') && (
                    <a
                        href={mapping.referenceUrl}
                        target="_blank"
                        rel="noopener noreferrer"
                        className={classes.link}
                    >
                        Official MITRE ATT&amp;CK Reference <Open16Regular aria-hidden="true" />
                    </a>
                )}
            </article>
        );
    };

    return (
        <section className={classes.panel} aria-labelledby="mitre-mapping-heading" data-testid="mitre-mapping-section">
            <div className={classes.header}>
                <div className={classes.titleRow}>
                    <ShieldCheckmark20Regular aria-hidden="true" />
                    <h2 id="mitre-mapping-heading" className={classes.panelTitle}>
                        MITRE ATT&amp;CK Defensive Mapping
                    </h2>
                </div>
                <Button
                    className={classes.mapButton}
                    appearance="primary"
                    size="small"
                    icon={isMapping ? <Spinner size="tiny" /> : <ShieldCheckmark20Regular />}
                    onClick={() => {
                        void handleMap();
                    }}
                    disabled={isMapping}
                    data-testid="generate-mitre-mapping-button"
                >
                    {isMapping ? 'Mapping...' : 'Generate ATT&CK Mapping'}
                </Button>
            </div>

            <p className={classes.subtitle}>
                Deterministic defensive classification using a curated local subset of official MITRE ATT&amp;CK
                Enterprise techniques. Associations are triage aids — never proof of adversary execution or attribution.
            </p>

            {error && (
                <div className={classes.errorBanner} role="alert" data-testid="mitre-error-banner">
                    <Warning20Regular aria-hidden="true" />
                    <span>{error}</span>
                </div>
            )}

            {mappingResult && (
                <div data-testid="mitre-mapping-results">
                    <div className={classes.overviewGrid}>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Findings Evaluated</div>
                            <div className={classes.statValue}>{mappingResult.totalFindingsEvaluated}</div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Mapped Techniques</div>
                            <div className={classes.statValue}>{mappingResult.mappings.length}</div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Insufficient Evidence</div>
                            <div className={classes.statValue}>
                                {mappingResult.insufficientEvidenceMappings.length}
                            </div>
                        </div>
                        <div className={classes.statCard}>
                            <div className={classes.statLabel}>Unmapped Findings</div>
                            <div className={classes.statValue}>{mappingResult.unmappedFindings.length}</div>
                        </div>
                    </div>

                    <p className={classes.bodyText} style={{ marginTop: '10px' }}>
                        <strong>Catalogue:</strong> <span className={classes.mono}>{mappingResult.catalogueVersion}</span>{' '}
                        · {mappingResult.sourceAttribution}
                    </p>

                    {mappingResult.evidenceIntegrityWarnings.length > 0 && (
                        <div className={classes.warningBanner} data-testid="mitre-integrity-warnings">
                            <strong>Evidence Integrity Warnings:</strong>
                            <ul className={classes.list}>
                                {mappingResult.evidenceIntegrityWarnings.map((w, idx) => (
                                    <li key={idx}>{w}</li>
                                ))}
                            </ul>
                        </div>
                    )}

                    <div className={classes.sectionBlock}>
                        <h3 className={classes.subTitle}>Technique Mappings ({mappingResult.mappings.length})</h3>
                        {mappingResult.mappings.length === 0 ? (
                            <p className={classes.emptyText}>No technique mappings met evidence thresholds.</p>
                        ) : (
                            mappingResult.mappings.map((m) => renderCard(m, false))
                        )}
                    </div>

                    {mappingResult.insufficientEvidenceMappings.length > 0 && (
                        <div className={classes.sectionBlock} data-testid="mitre-insufficient-section">
                            <h3 className={classes.subTitle}>
                                Insufficient-Evidence Associations ({mappingResult.insufficientEvidenceMappings.length})
                            </h3>
                            {mappingResult.insufficientEvidenceMappings.map((m) => renderCard(m, true))}
                        </div>
                    )}

                    {mappingResult.unmappedFindings.length > 0 && (
                        <div className={classes.sectionBlock} data-testid="mitre-unmapped-section">
                            <h3 className={classes.subTitle}>
                                Unmapped Findings ({mappingResult.unmappedFindings.length})
                            </h3>
                            <ul className={classes.list}>
                                {mappingResult.unmappedFindings.map((u) => (
                                    <li key={u.findingId}>
                                        <strong>
                                            {u.findingId} ({u.ruleId})
                                        </strong>
                                        : {u.title} — {u.reason}
                                    </li>
                                ))}
                            </ul>
                        </div>
                    )}

                    {mappingResult.overallLimitations.length > 0 && (
                        <div className={classes.sectionBlock}>
                            <h3 className={classes.subTitle}>Overall Limitations</h3>
                            <ul className={classes.list}>
                                {mappingResult.overallLimitations.map((lim, idx) => (
                                    <li key={idx}>{lim}</li>
                                ))}
                            </ul>
                        </div>
                    )}
                </div>
            )}
        </section>
    );
};

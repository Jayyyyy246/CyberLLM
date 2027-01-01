// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { useMsal } from '@azure/msal-react';
import { Badge, Button, Spinner, makeStyles, shorthands } from '@fluentui/react-components';
import {
    ArrowLeft20Regular,
    BookOpen20Regular,
    Delete20Regular,
    Open16Regular,
    Search20Regular,
    Warning20Regular,
} from '@fluentui/react-icons';
import * as React from 'react';
import { AuthHelper } from '../../libs/auth/AuthHelper';
import { ThreatIntelAskResponse, ThreatIntelCatalogueSummary, ThreatIntelStatusResponse } from '../../libs/models/ThreatIntel';
import { ThreatIntelService, ThreatIntelServiceError } from '../../libs/services/ThreatIntelService';

const SUGGESTED_QUESTIONS = [
    'What are tactics and techniques in MITRE ATT&CK?',
    'What Windows Security Event IDs track failed and successful logons?',
    'Where are Linux authentication logs stored?',
    'What are the phases of the NIST incident response lifecycle?',
    'How do defenders reduce privilege escalation risk?',
];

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
            'radial-gradient(ellipse 55% 40% at 88% 0%, rgba(139, 92, 246, 0.16), transparent 65%), radial-gradient(ellipse 35% 30% at 12% 4%, rgba(96, 165, 250, 0.08), transparent 60%)',
        '@media (max-width: 744px)': {
            ...shorthands.padding('16px'),
        },
    },
    header: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'flex-start',
        flexWrap: 'wrap',
        ...shorthands.gap('12px'),
    },
    titleBlock: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('4px'),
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
        ...shorthands.margin(0),
    },
    headerActions: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
    },
    panel: {
        backgroundColor: 'rgba(19, 24, 36, 0.88)',
        ...shorthands.border('1px', 'solid', '#232c42'),
        ...shorthands.borderRadius('12px'),
        ...shorthands.padding('18px'),
    },
    panelTitle: {
        fontSize: '14px',
        fontWeight: 600,
        color: '#eef2fb',
        ...shorthands.margin('0', '0', '10px', '0'),
    },
    textarea: {
        width: '100%',
        minHeight: '88px',
        resize: 'vertical',
        backgroundColor: '#0b0f18',
        color: '#e5e9f2',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('10px', '12px'),
        fontSize: '13.5px',
        lineHeight: '20px',
        boxSizing: 'border-box',
        ':focus': {
            ...shorthands.borderColor('#7c5cff'),
            ...shorthands.outline('2px', 'solid', 'rgba(124, 92, 255, 0.35)'),
        },
    },
    chipRow: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('6px'),
        marginTop: '10px',
    },
    chip: {
        backgroundColor: '#151c2e',
        color: '#b8c7e6',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ...shorthands.borderRadius('999px'),
        ...shorthands.padding('5px', '11px'),
        fontSize: '12px',
        cursor: 'pointer',
        ':hover': {
            ...shorthands.borderColor('#7c5cff'),
            color: '#ffffff',
        },
    },
    controlsRow: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('10px'),
        marginTop: '12px',
    },
    askButton: {
        backgroundColor: '#6d5dfc',
        color: '#ffffff',
        ':hover': {
            backgroundColor: '#7c6dff',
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
    answerText: {
        fontSize: '13.5px',
        color: '#e5e9f2',
        lineHeight: '21px',
        whiteSpace: 'pre-wrap',
        ...shorthands.margin('8px', '0', '0', '0'),
    },
    sourceCard: {
        backgroundColor: '#0e131f',
        ...shorthands.border('1px', 'solid', '#242e47'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('12px'),
        marginBottom: '8px',
    },
    mono: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '11.5px',
        color: '#9fb4dc',
    },
    link: {
        display: 'inline-flex',
        alignItems: 'center',
        ...shorthands.gap('4px'),
        color: '#7ab0ff',
        fontSize: '12px',
        marginTop: '4px',
        textDecorationLine: 'none',
        ':hover': {
            textDecorationLine: 'underline',
        },
    },
    list: {
        ...shorthands.margin('6px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12px',
        color: '#aeb9d1',
        lineHeight: '18px',
    },
    metaText: {
        fontSize: '12px',
        color: '#8f9bb4',
    },
});

const getStatusStyle = (status: string) => {
    switch (status) {
        case 'Sufficient':
            return { backgroundColor: 'rgba(52, 211, 153, 0.16)', borderColor: '#34d399', color: '#6ee7b7' };
        case 'Conflicting':
            return { backgroundColor: 'rgba(239, 68, 68, 0.16)', borderColor: '#f87171', color: '#fca5a5' };
        case 'Ambiguous':
            return { backgroundColor: 'rgba(245, 158, 11, 0.16)', borderColor: '#fbbf24', color: '#fcd34d' };
        default:
            return { backgroundColor: 'rgba(148, 163, 184, 0.16)', borderColor: '#94a3b8', color: '#cbd5e1' };
    }
};

export interface IThreatIntelExplorerViewProps {
    onNavigateToChat: () => void;
    onNavigateToLogAnalyst?: () => void;
    service?: ThreatIntelService;
}

export const ThreatIntelExplorerView: React.FC<IThreatIntelExplorerViewProps> = ({
    onNavigateToChat,
    onNavigateToLogAnalyst,
    service: injectedService,
}) => {
    const classes = useClasses();
    const { instance, inProgress } = useMsal();
    const service = React.useMemo(() => injectedService ?? new ThreatIntelService(), [injectedService]);

    const [question, setQuestion] = React.useState('');
    const [previousQuestion, setPreviousQuestion] = React.useState<string | undefined>(undefined);
    const [response, setResponse] = React.useState<ThreatIntelAskResponse | null>(null);
    const [isLoading, setIsLoading] = React.useState(false);
    const [error, setError] = React.useState<string | null>(null);
    const [statusInfo, setStatusInfo] = React.useState<ThreatIntelStatusResponse | null>(null);
    const [catalogueInfo, setCatalogueInfo] = React.useState<ThreatIntelCatalogueSummary | null>(null);
    const [metaError, setMetaError] = React.useState<string | null>(null);

    React.useEffect(() => {
        if (typeof service.getStatus !== 'function' && typeof service.getCatalogue !== 'function') {
            return;
        }
        let cancelled = false;
        const loadMetadata = async () => {
            try {
                let accessToken: string | undefined;
                if (AuthHelper.isAuthAAD()) {
                    accessToken = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
                }
                const [statusRes, catRes] = await Promise.all([
                    typeof service.getStatus === 'function' ? service.getStatus(accessToken) : Promise.resolve(null),
                    typeof service.getCatalogue === 'function'
                        ? service.getCatalogue(accessToken)
                        : Promise.resolve(null),
                ]);
                if (!cancelled) {
                    if (statusRes) {
                        setStatusInfo(statusRes);
                    }
                    if (catRes) {
                        setCatalogueInfo(catRes);
                    }
                }
            } catch {
                if (!cancelled) {
                    setMetaError('Live catalogue status could not be loaded.');
                }
            }
        };
        void loadMetadata();
        return () => {
            cancelled = true;
        };
    }, [instance, inProgress, service]);

    const handleAsk = React.useCallback(async () => {
        if (isLoading) {
            return;
        }
        if (!question.trim()) {
            setError('Please enter a defensive cybersecurity question.');
            return;
        }

        setIsLoading(true);
        setError(null);
        try {
            let accessToken: string | undefined;
            if (AuthHelper.isAuthAAD()) {
                accessToken = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
            }
            const res = await service.ask(
                {
                    question: question.trim(),
                    previousQuestion,
                    useLocalLlm: true,
                },
                accessToken,
            );
            setResponse(res);
            setPreviousQuestion(res.evidenceStatus === 'Sufficient' ? question.trim() : undefined);
        } catch (err: unknown) {
            if (err instanceof ThreatIntelServiceError) {
                setError(err.message);
            } else {
                setError('An unexpected error occurred while querying the knowledge base.');
            }
        } finally {
            setIsLoading(false);
        }
    }, [isLoading, question, previousQuestion, instance, inProgress, service]);

    const handleClear = React.useCallback(() => {
        setQuestion('');
        setPreviousQuestion(undefined);
        setResponse(null);
        setError(null);
    }, []);

    return (
        <div className={classes.shell} data-testid="threat-intel-view">
            <header className={classes.header}>
                <div className={classes.titleBlock}>
                    <h1 className={classes.pageTitle}>
                        <BookOpen20Regular aria-hidden="true" style={{ marginRight: '8px', verticalAlign: 'middle' }} />
                        Threat Intelligence Knowledge Explorer
                    </h1>
                    <p className={classes.subtitle}>
                        Ask defensive cybersecurity questions grounded strictly in the local, versioned knowledge base.
                    </p>
                </div>
                <div className={classes.headerActions}>
                    {onNavigateToLogAnalyst && (
                        <Button className={classes.secondaryButton} onClick={onNavigateToLogAnalyst}>
                            Security Log Analyst
                        </Button>
                    )}
                    <Button
                        className={classes.secondaryButton}
                        icon={<ArrowLeft20Regular />}
                        onClick={onNavigateToChat}
                    >
                        Back to Chat
                    </Button>
                </div>
            </header>

            <section className={classes.panel} aria-labelledby="ti-ask-heading">
                <h2 id="ti-ask-heading" className={classes.panelTitle}>
                    Ask a Defensive Question
                </h2>
                <textarea
                    className={classes.textarea}
                    data-testid="ti-question-input"
                    aria-label="Defensive cybersecurity question"
                    placeholder="Ask about MITRE ATT&CK, Windows/Linux logging, authentication protections, incident response, or hardening..."
                    value={question}
                    onChange={(e) => {
                        setQuestion(e.target.value);
                        if (error) {
                            setError(null);
                        }
                    }}
                    maxLength={1000}
                />

                <div className={classes.chipRow} aria-label="Suggested defensive questions">
                    {SUGGESTED_QUESTIONS.map((suggested) => (
                        <button
                            key={suggested}
                            type="button"
                            className={classes.chip}
                            onClick={() => {
                                setQuestion(suggested);
                                setError(null);
                            }}
                        >
                            {suggested}
                        </button>
                    ))}
                </div>

                <div className={classes.controlsRow}>
                    <span className={classes.metaText} data-testid="ti-retrieval-meta">
                        {response
                            ? `Catalogue: ${response.catalogueVersion} • Retrieval: ${response.retrievalMode}${
                                  response.embeddingModel ? ` (${response.embeddingModel})` : ''
                              }`
                            : 'Local-first • Evidence-gated'}
                    </span>
                    <div style={{ display: 'flex', gap: '8px' }}>
                        <Button
                            className={classes.secondaryButton}
                            icon={<Delete20Regular />}
                            onClick={handleClear}
                            disabled={isLoading || (!question && !response && !error)}
                            data-testid="ti-clear-button"
                        >
                            Clear
                        </Button>
                        <Button
                            className={classes.askButton}
                            appearance="primary"
                            icon={isLoading ? <Spinner size="tiny" /> : <Search20Regular />}
                            onClick={() => {
                                void handleAsk();
                            }}
                            disabled={isLoading}
                            data-testid="ti-ask-button"
                        >
                            {isLoading ? 'Searching...' : 'Ask'}
                        </Button>
                    </div>
                </div>

                {error && (
                    <div className={classes.errorBanner} role="alert" data-testid="ti-error-banner">
                        <Warning20Regular aria-hidden="true" />
                        <span>{error}</span>
                    </div>
                )}
            </section>

            {response && (
                <>
                    <section className={classes.panel} data-testid="ti-answer-panel">
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '8px' }}>
                            <h2 className={classes.panelTitle} style={{ marginBottom: 0 }}>
                                Answer
                            </h2>
                            <div style={{ display: 'flex', gap: '8px', flexWrap: 'wrap' }}>
                                <Badge appearance="outline" data-testid="ti-retrieval-mode">
                                    Mode: {response.retrievalMode}
                                </Badge>
                                <Badge appearance="outline" style={getStatusStyle(response.evidenceStatus)} data-testid="ti-evidence-status">
                                    Evidence: {response.evidenceStatus}
                                </Badge>
                            </div>
                        </div>
                        <p className={classes.answerText} data-testid="ti-answer-text">
                            {response.answer}
                        </p>
                    </section>

                    <section className={classes.panel} data-testid="ti-citations-panel">
                        <h2 className={classes.panelTitle}>
                            Verified Citations ({response.verifiedCitations.length})
                        </h2>
                        {response.verifiedCitations.length === 0 ? (
                            <p className={classes.metaText}>
                                No verified citations met the evidence threshold for this question.
                            </p>
                        ) : (
                            response.verifiedCitations.map((src) => (
                                <article key={src.documentId} className={classes.sourceCard} data-testid={`ti-source-${src.documentId}`}>
                                    <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: '6px' }}>
                                        <span className={classes.mono}>
                                            {src.documentId} · v{src.version}
                                            {src.publicationDate ? ` · ${src.publicationDate}` : ''}
                                        </span>
                                        <span className={classes.mono}>
                                            Combined: {(src.combinedScore * 100).toFixed(0)}% · Lex:{' '}
                                            {(src.lexicalScore * 100).toFixed(0)}%
                                            {src.semanticScore !== null
                                                ? ` · Sem: ${(src.semanticScore * 100).toFixed(0)}%`
                                                : ''}
                                        </span>
                                    </div>
                                    <div style={{ fontWeight: 600, fontSize: '13.5px', color: '#f3f6fc', marginTop: '4px' }}>
                                        {src.title}
                                    </div>
                                    <div className={classes.metaText}>{src.primarySourceName}</div>
                                    <p className={classes.answerText} style={{ fontSize: '12.5px', color: '#b8c3da' }}>
                                        {src.snippet}
                                    </p>
                                    {src.sourceUrl.startsWith('https://') && (
                                        <a href={src.sourceUrl} target="_blank" rel="noopener noreferrer" className={classes.link}>
                                            Primary Source <Open16Regular aria-hidden="true" />
                                        </a>
                                    )}
                                </article>
                            ))
                        )}
                    </section>

                    {response.limitations.length > 0 && (
                        <section className={classes.panel}>
                            <h2 className={classes.panelTitle}>Limitations</h2>
                            <ul className={classes.list}>
                                {response.limitations.map((lim, idx) => (
                                    <li key={idx}>{lim}</li>
                                ))}
                            </ul>
                        </section>
                    )}
                </>
            )}

            {(statusInfo !== null || catalogueInfo !== null || metaError !== null) && (
                <section className={classes.panel} aria-labelledby="ti-catalogue-heading" data-testid="ti-catalogue-panel">
                    <h2 id="ti-catalogue-heading" className={classes.panelTitle}>
                        Local Knowledge Catalogue
                    </h2>
                    {metaError && (
                        <div className={classes.metaText} role="status">
                            {metaError}
                        </div>
                    )}
                    {statusInfo && (
                        <div
                            style={{
                                display: 'grid',
                                gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))',
                                gap: '10px',
                                marginBottom: catalogueInfo && catalogueInfo.documents.length > 0 ? '14px' : 0,
                            }}
                        >
                            <div style={{ background: '#0e1019', border: '1px solid rgba(167,139,250,0.22)', borderRadius: '10px', padding: '10px 12px' }}>
                                <div className={classes.metaText}>Version</div>
                                <div style={{ fontSize: '13px', fontWeight: 600, color: '#f4f5fb', marginTop: '3px' }}>
                                    {statusInfo.catalogueVersion}
                                </div>
                            </div>
                            <div style={{ background: '#0e1019', border: '1px solid rgba(96,165,250,0.22)', borderRadius: '10px', padding: '10px 12px' }}>
                                <div className={classes.metaText}>Documents</div>
                                <div style={{ fontSize: '16px', fontWeight: 700, color: '#f4f5fb', marginTop: '2px' }}>
                                    {statusInfo.documentCount}
                                </div>
                            </div>
                            <div style={{ background: '#0e1019', border: '1px solid rgba(52,211,153,0.22)', borderRadius: '10px', padding: '10px 12px' }}>
                                <div className={classes.metaText}>Embedded</div>
                                <div style={{ fontSize: '16px', fontWeight: 700, color: '#6ee7b7', marginTop: '2px' }}>
                                    {statusInfo.embeddedDocumentCount}/{statusInfo.documentCount}
                                </div>
                            </div>
                            <div style={{ background: '#0e1019', border: '1px solid rgba(255,255,255,0.1)', borderRadius: '10px', padding: '10px 12px' }}>
                                <div className={classes.metaText}>Embedding Model</div>
                                <div style={{ fontSize: '12.5px', fontWeight: 600, color: '#c4b5fd', marginTop: '4px' }}>
                                    {statusInfo.embeddingModel ?? 'Not configured'}
                                </div>
                            </div>
                        </div>
                    )}
                    {catalogueInfo && catalogueInfo.documents.length > 0 && (
                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: '10px' }}>
                            {catalogueInfo.documents.map((doc) => (
                                <div
                                    key={doc.documentId}
                                    style={{
                                        background: '#0e1019',
                                        border: '1px solid rgba(255,255,255,0.08)',
                                        borderRadius: '10px',
                                        padding: '10px 12px',
                                    }}
                                >
                                    <div style={{ fontSize: '12.5px', fontWeight: 600, color: '#eef0fa' }}>{doc.title}</div>
                                    <div className={classes.metaText} style={{ marginTop: '4px' }}>
                                        {doc.documentId} · {doc.category} · v{doc.version}
                                    </div>
                                </div>
                            ))}
                        </div>
                    )}
                </section>
            )}
        </div>
    );
};

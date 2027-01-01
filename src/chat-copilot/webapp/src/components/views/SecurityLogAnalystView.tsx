// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { useMsal } from '@azure/msal-react';
import {
    Badge,
    Button,
    Spinner,
    makeStyles,
    shorthands,
    tokens,
} from '@fluentui/react-components';
import {
    ArrowLeft20Regular,
    ArrowSync20Regular,
    ArrowUpload20Regular,
    BookOpen20Regular,
    Chat20Regular,
    Delete20Regular,
    DocumentArrowDown20Regular,
    DocumentSearch20Regular,
    Settings20Regular,
    ShieldCheckmark20Regular,
    Warning20Regular,
} from '@fluentui/react-icons';
import * as React from 'react';
import { AuthHelper } from '../../libs/auth/AuthHelper';
import {
    BackendConnectionStatus,
    LogAnalysisReport,
    LogFinding,
    LogFindingSeverity,
    MAX_LOG_INPUT_BYTES,
    NormalizedLogEvent,
} from '../../libs/models/LogAnalysis';
import { LogAnalysisService, LogAnalysisServiceError } from '../../libs/services/LogAnalysisService';
import {
    SYNTHETIC_LINUX_LOG_SAMPLE,
    SYNTHETIC_WINDOWS_LOG_SAMPLE,
} from '../../libs/utils/syntheticLogSamples';
import { SettingsDialog } from '../header/settings-dialog/SettingsDialog';
import { IncidentReportSection } from './IncidentReportSection';
import { MitreMappingSection } from './MitreMappingSection';

const useClasses = makeStyles({
    shell: {
        display: 'flex',
        height: '100%',
        width: '100%',
        backgroundColor: '#0a0b10',
        color: '#f4f5fb',
        backgroundImage:
            'radial-gradient(ellipse 50% 35% at 88% 0%, rgba(139, 92, 246, 0.14), transparent 65%), radial-gradient(ellipse 35% 30% at 15% 5%, rgba(59, 130, 246, 0.08), transparent 60%)',
        ...shorthands.overflow('hidden'),
        '@media (max-width: 900px)': {
            flexDirection: 'column',
            overflowY: 'auto',
        },
    },
    sidebar: {
        width: '232px',
        minWidth: '232px',
        display: 'flex',
        flexDirection: 'column',
        justifyContent: 'space-between',
        backgroundColor: '#0f1420',
        ...shorthands.borderRight('1px', 'solid', '#1f2739'),
        ...shorthands.padding('18px', '14px'),
        boxSizing: 'border-box',
        '@media (max-width: 900px)': {
            width: '100%',
            minWidth: 'auto',
            ...shorthands.borderRight('none'),
            ...shorthands.borderBottom('1px', 'solid', '#1f2739'),
            ...shorthands.padding('12px', '16px'),
        },
    },
    brandRow: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('10px'),
        ...shorthands.padding('4px', '8px', '18px', '8px'),
        '@media (max-width: 900px)': {
            ...shorthands.padding('0', '0', '10px', '0'),
        },
    },
    brandMark: {
        width: '32px',
        height: '32px',
        ...shorthands.borderRadius('8px'),
        backgroundImage: 'linear-gradient(135deg, #6d5dfc 0%, #3b82f6 100%)',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        color: '#ffffff',
        flexShrink: 0,
    },
    brandTitle: {
        fontSize: '15px',
        fontWeight: 700,
        letterSpacing: '0.02em',
        color: '#f3f6fc',
    },
    brandSub: {
        fontSize: '11px',
        color: '#8b95ad',
        marginTop: '1px',
    },
    navGroup: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('4px'),
        '@media (max-width: 900px)': {
            flexDirection: 'row',
            flexWrap: 'wrap',
        },
    },
    navButton: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('10px'),
        width: '100%',
        ...shorthands.padding('9px', '10px'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.border('1px', 'solid', 'transparent'),
        backgroundColor: 'transparent',
        color: '#a8b2c8',
        fontSize: '13px',
        fontWeight: 500,
        cursor: 'pointer',
        textAlign: 'left',
        ':hover': {
            backgroundColor: '#171e2f',
            color: '#e5e9f2',
        },
        ':focus-visible': {
            ...shorthands.outline('2px', 'solid', '#7c5cff'),
            outlineOffset: '1px',
        },
        '@media (max-width: 900px)': {
            width: 'auto',
        },
    },
    navButtonActive: {
        backgroundColor: 'rgba(124, 92, 255, 0.14)',
        ...shorthands.borderColor('rgba(124, 92, 255, 0.45)'),
        color: '#f3f6fc',
        ':hover': {
            backgroundColor: 'rgba(124, 92, 255, 0.2)',
            color: '#ffffff',
        },
    },
    navButtonDisabled: {
        color: '#5b657d',
        cursor: 'not-allowed',
        ':hover': {
            backgroundColor: 'transparent',
            color: '#5b657d',
        },
    },
    sidebarFooter: {
        ...shorthands.padding('12px', '8px', '0', '8px'),
        ...shorthands.borderTop('1px', 'solid', '#1f2739'),
        fontSize: '11px',
        color: '#79849d',
        lineHeight: '16px',
        '@media (max-width: 900px)': {
            display: 'none',
        },
    },
    main: {
        flexGrow: 1,
        display: 'flex',
        flexDirection: 'column',
        overflowY: 'auto',
        ...shorthands.padding('22px', '28px', '32px', '28px'),
        ...shorthands.gap('18px'),
        backgroundImage:
            'radial-gradient(circle at top right, rgba(79, 140, 255, 0.08), transparent 42%), radial-gradient(circle at top left, rgba(124, 92, 255, 0.07), transparent 36%)',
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
    headerTitleBlock: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('4px'),
    },
    pageTitle: {
        fontSize: '22px',
        fontWeight: 700,
        color: '#f5f7fc',
        ...shorthands.margin(0),
        lineHeight: '28px',
    },
    pageSubtitle: {
        fontSize: '13px',
        color: '#95a0b8',
        ...shorthands.margin(0),
    },
    headerActions: {
        display: 'flex',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('10px'),
    },
    statusPill: {
        display: 'inline-flex',
        alignItems: 'center',
        ...shorthands.gap('7px'),
        ...shorthands.padding('6px', '11px'),
        ...shorthands.borderRadius('999px'),
        ...shorthands.border('1px', 'solid', '#242e44'),
        backgroundColor: 'rgba(19, 25, 39, 0.85)',
        fontSize: '12px',
        color: '#c9d2e6',
    },
    statusDotConnected: {
        width: '8px',
        height: '8px',
        ...shorthands.borderRadius('50%'),
        backgroundColor: '#34d399',
    },
    statusDotUnreachable: {
        width: '8px',
        height: '8px',
        ...shorthands.borderRadius('50%'),
        backgroundColor: '#f87171',
    },
    statusDotChecking: {
        width: '8px',
        height: '8px',
        ...shorthands.borderRadius('50%'),
        backgroundColor: '#60a5fa',
    },
    panel: {
        backgroundColor: 'rgba(19, 24, 36, 0.86)',
        ...shorthands.border('1px', 'solid', '#232c42'),
        ...shorthands.borderRadius('12px'),
        ...shorthands.padding('16px', '18px'),
        backdropFilter: 'blur(8px)',
    },
    panelHeader: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('10px'),
        marginBottom: '12px',
    },
    panelTitle: {
        fontSize: '14px',
        fontWeight: 600,
        color: '#eef2fb',
        ...shorthands.margin(0),
    },
    formatTagRow: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('6px'),
    },
    formatTag: {
        fontSize: '11px',
        color: '#a8b7d8',
        backgroundColor: 'rgba(79, 140, 255, 0.1)',
        ...shorthands.border('1px', 'solid', 'rgba(79, 140, 255, 0.25)'),
        ...shorthands.borderRadius('6px'),
        ...shorthands.padding('2px', '8px'),
    },
    textarea: {
        width: '100%',
        minHeight: '164px',
        resize: 'vertical',
        backgroundColor: '#0b0f18',
        color: '#e5e9f2',
        ...shorthands.border('1px', 'solid', '#2a354f'),
        ...shorthands.borderRadius('8px'),
        ...shorthands.padding('12px'),
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '12.5px',
        lineHeight: '18px',
        boxSizing: 'border-box',
        ':focus': {
            ...shorthands.borderColor('#7c5cff'),
            ...shorthands.outline('2px', 'solid', 'rgba(124, 92, 255, 0.35)'),
        },
    },
    inputControls: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('10px'),
        marginTop: '12px',
    },
    buttonGroup: {
        display: 'flex',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
    },
    metaText: {
        fontSize: '11.5px',
        color: '#8894ae',
    },
    analyzeButton: {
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
        alignItems: 'flex-start',
        justifyContent: 'space-between',
        ...shorthands.gap('12px'),
        marginTop: '12px',
        ...shorthands.padding('10px', '12px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: 'rgba(239, 68, 68, 0.12)',
        ...shorthands.border('1px', 'solid', 'rgba(248, 113, 113, 0.45)'),
        color: '#fecaca',
        fontSize: '13px',
    },
    overviewGrid: {
        display: 'grid',
        gridTemplateColumns: 'repeat(5, minmax(0, 1fr))',
        ...shorthands.gap('12px'),
        '@media (max-width: 1100px)': {
            gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
        },
        '@media (max-width: 640px)': {
            gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
        },
    },
    statCard: {
        backgroundColor: 'rgba(19, 24, 36, 0.88)',
        ...shorthands.border('1px', 'solid', '#232c42'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.padding('14px', '16px'),
    },
    statLabel: {
        fontSize: '11.5px',
        color: '#8f9bb4',
        textTransform: 'uppercase',
        letterSpacing: '0.04em',
    },
    statValue: {
        fontSize: '24px',
        fontWeight: 700,
        color: '#f3f6fc',
        marginTop: '6px',
    },
    statSub: {
        fontSize: '11px',
        color: '#7c8aa6',
        marginTop: '4px',
    },
    summaryText: {
        fontSize: '13px',
        color: '#cdd6ea',
        lineHeight: '20px',
        ...shorthands.margin(0),
    },
    splitGrid: {
        display: 'grid',
        gridTemplateColumns: 'minmax(0, 1.15fr) minmax(0, 0.85fr)',
        ...shorthands.gap('16px'),
        alignItems: 'start',
        '@media (max-width: 1080px)': {
            gridTemplateColumns: 'minmax(0, 1fr)',
        },
    },
    findingsList: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('10px'),
    },
    findingCard: {
        width: '100%',
        textAlign: 'left',
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('8px'),
        ...shorthands.padding('14px'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.border('1px', 'solid', '#26314a'),
        backgroundColor: '#111624',
        color: '#e5e9f2',
        cursor: 'pointer',
        ':hover': {
            ...shorthands.borderColor('#4f8cff'),
            backgroundColor: '#151c2e',
        },
        ':focus-visible': {
            ...shorthands.outline('2px', 'solid', '#7c5cff'),
            outlineOffset: '1px',
        },
    },
    findingCardSelected: {
        ...shorthands.borderColor('#7c5cff'),
        backgroundColor: 'rgba(124, 92, 255, 0.1)',
    },
    findingTopRow: {
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
    },
    findingIdText: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '12px',
        color: '#a8b7d8',
    },
    findingTitle: {
        fontSize: '14px',
        fontWeight: 600,
        color: '#f3f6fc',
        ...shorthands.margin(0),
    },
    findingBody: {
        fontSize: '12.5px',
        color: '#b8c3da',
        lineHeight: '18px',
        ...shorthands.margin(0),
    },
    findingMetaGrid: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('4px'),
        fontSize: '12px',
        color: '#9ca8c2',
    },
    recommendationList: {
        ...shorthands.margin('4px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12px',
        color: '#c2cce0',
        lineHeight: '18px',
    },
    evidenceCard: {
        ...shorthands.padding('12px'),
        ...shorthands.borderRadius('8px'),
        backgroundColor: '#0c111c',
        ...shorthands.border('1px', 'solid', 'rgba(124, 92, 255, 0.35)'),
        marginBottom: '10px',
    },
    evidenceHeader: {
        display: 'flex',
        justifyContent: 'space-between',
        flexWrap: 'wrap',
        ...shorthands.gap('8px'),
        fontSize: '11.5px',
        color: '#9fb0d4',
        marginBottom: '6px',
    },
    rawLogPre: {
        ...shorthands.margin(0),
        ...shorthands.padding('8px', '10px'),
        ...shorthands.borderRadius('6px'),
        backgroundColor: '#070a11',
        color: '#e2e8f0',
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '12px',
        lineHeight: '17px',
        whiteSpace: 'pre-wrap',
        wordBreak: 'break-word',
        ...shorthands.border('1px', 'solid', '#1e2638'),
    },
    flagRow: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('6px'),
        marginTop: '8px',
    },
    tableWrap: {
        overflowX: 'auto',
    },
    timelineTable: {
        width: '100%',
        borderCollapse: 'collapse',
        fontSize: '12.5px',
    },
    th: {
        textAlign: 'left',
        ...shorthands.padding('9px', '10px'),
        color: '#8e9bb6',
        fontWeight: 600,
        fontSize: '11.5px',
        textTransform: 'uppercase',
        letterSpacing: '0.03em',
        ...shorthands.borderBottom('1px', 'solid', '#242f47'),
        whiteSpace: 'nowrap',
    },
    td: {
        ...shorthands.padding('10px'),
        color: '#d4dcee',
        ...shorthands.borderBottom('1px', 'solid', '#1c2436'),
        verticalAlign: 'top',
    },
    timelineRowHighlighted: {
        backgroundColor: 'rgba(124, 92, 255, 0.14)',
    },
    mono: {
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        fontSize: '12px',
        whiteSpace: 'nowrap',
    },
    emptyState: {
        ...shorthands.padding('26px', '18px'),
        textAlign: 'center',
        color: '#8e9bb6',
        fontSize: '13px',
    },
    hiddenInput: {
        display: 'none',
    },
    limitationsList: {
        ...shorthands.margin('8px', '0', '0', '0'),
        paddingLeft: '18px',
        fontSize: '12.5px',
        color: '#aeb9d1',
        lineHeight: '19px',
    },
    kbRow: {
        display: 'flex',
        flexWrap: 'wrap',
        ...shorthands.gap('6px'),
        marginTop: '10px',
    },
});

const getSeverityAppearance = (severity: LogFindingSeverity) => {
    switch (severity) {
        case 'High':
            return { background: 'rgba(239, 68, 68, 0.18)', border: '#f87171', color: '#fca5a5' };
        case 'Medium':
            return { background: 'rgba(245, 158, 11, 0.18)', border: '#fbbf24', color: '#fcd34d' };
        case 'Low':
            return { background: 'rgba(59, 130, 246, 0.18)', border: '#60a5fa', color: '#93c5fd' };
        case 'Info':
        default:
            return { background: 'rgba(148, 163, 184, 0.16)', border: '#94a3b8', color: '#cbd5e1' };
    }
};

const getUtf8ByteLength = (value: string): number => {
    if (typeof TextEncoder !== 'undefined') {
        return new TextEncoder().encode(value).length;
    }
    return value.length;
};

const formatTimestampDisplay = (timestamp: string | null): string => {
    if (!timestamp) {
        return 'Missing timestamp';
    }
    return timestamp;
};

export interface ISecurityLogAnalystViewProps {
    onNavigateToChat: () => void;
    onNavigateToThreatIntel?: () => void;
    service?: LogAnalysisService;
    hideSidebar?: boolean;
}

export const SecurityLogAnalystView: React.FC<ISecurityLogAnalystViewProps> = ({
    onNavigateToChat,
    onNavigateToThreatIntel,
    service: injectedService,
    hideSidebar = false,
}) => {
    const classes = useClasses();
    const { instance, inProgress } = useMsal();
    const fileInputRef = React.useRef<HTMLInputElement | null>(null);
    const service = React.useMemo(() => injectedService ?? new LogAnalysisService(), [injectedService]);

    const [rawLog, setRawLog] = React.useState('');
    const [analysisResult, setAnalysisResult] = React.useState<LogAnalysisReport | null>(null);
    const [isAnalyzing, setIsAnalyzing] = React.useState(false);
    const [error, setError] = React.useState<string | null>(null);
    const [selectedFindingId, setSelectedFindingId] = React.useState<string | null>(null);
    const [backendStatus, setBackendStatus] = React.useState<BackendConnectionStatus>('checking');
    const [openSettingsDialog, setOpenSettingsDialog] = React.useState(false);

    const checkHealth = React.useCallback(async () => {
        setBackendStatus('checking');
        const healthy = await service.checkBackendHealth();
        setBackendStatus(healthy ? 'connected' : 'unreachable');
    }, [service]);

    React.useEffect(() => {
        void checkHealth();
    }, [checkHealth]);

    const inputByteCount = React.useMemo(() => getUtf8ByteLength(rawLog), [rawLog]);

    const selectedFinding: LogFinding | null = React.useMemo(() => {
        if (!analysisResult || !selectedFindingId) {
            return null;
        }
        return analysisResult.findings.find((finding) => finding.findingId === selectedFindingId) ?? null;
    }, [analysisResult, selectedFindingId]);

    const recordMap = React.useMemo(() => {
        const map = new Map<string, NormalizedLogEvent>();
        if (analysisResult) {
            for (const item of analysisResult.timeline) {
                map.set(item.recordId, item);
            }
        }
        return map;
    }, [analysisResult]);

    const highlightedRecordIds = React.useMemo(() => {
        return new Set(selectedFinding?.supportingRecordIds ?? []);
    }, [selectedFinding]);

    const evidenceEvents = React.useMemo(() => {
        if (!selectedFinding) {
            return [];
        }
        return selectedFinding.supportingRecordIds
            .map((id) => recordMap.get(id))
            .filter((item): item is NormalizedLogEvent => Boolean(item));
    }, [selectedFinding, recordMap]);

    const handleAnalyze = React.useCallback(async () => {
        if (isAnalyzing) {
            return;
        }

        if (!rawLog.trim()) {
            setError('Please paste log records or load a synthetic sample before running analysis.');
            return;
        }

        if (inputByteCount > MAX_LOG_INPUT_BYTES) {
            setError(
                `Log input exceeds the ${(MAX_LOG_INPUT_BYTES / 1024).toFixed(0)} KiB maximum size limit. Trim the input and try again.`,
            );
            return;
        }

        setIsAnalyzing(true);
        setError(null);

        try {
            let accessToken: string | undefined;
            if (AuthHelper.isAuthAAD()) {
                accessToken = await AuthHelper.getSKaaSAccessToken(instance, inProgress);
            }
            const report = await service.analyzeLogs(rawLog, accessToken);
            setAnalysisResult(report);
            setSelectedFindingId(report.findings.length > 0 ? report.findings[0].findingId : null);
            setBackendStatus('connected');
        } catch (err: unknown) {
            if (err instanceof LogAnalysisServiceError) {
                setError(err.message);
                if (err.isNetworkError) {
                    setBackendStatus('unreachable');
                }
            } else {
                setError('An unexpected error occurred while analyzing logs. Please try again.');
            }
        } finally {
            setIsAnalyzing(false);
        }
    }, [isAnalyzing, rawLog, inputByteCount, instance, inProgress, service]);

    const handleClear = React.useCallback(() => {
        setRawLog('');
        setAnalysisResult(null);
        setSelectedFindingId(null);
        setError(null);
    }, []);

    const handleLoadSample = React.useCallback((sample: string) => {
        setRawLog(sample);
        setError(null);
    }, []);

    const handleFileUpload = React.useCallback((event: React.ChangeEvent<HTMLInputElement>) => {
        const file = event.target.files?.[0];
        event.target.value = '';
        if (!file) {
            return;
        }
        if (file.size > MAX_LOG_INPUT_BYTES) {
            setError(
                `Selected file exceeds the ${(MAX_LOG_INPUT_BYTES / 1024).toFixed(0)} KiB limit. Choose a smaller log file.`,
            );
            return;
        }

        const reader = new FileReader();
        reader.onload = () => {
            const content = typeof reader.result === 'string' ? reader.result : '';
            setRawLog(content);
            setError(null);
        };
        reader.onerror = () => {
            setError('Failed to read the selected local file.');
        };
        reader.readAsText(file);
    }, []);

    const handleExportJson = React.useCallback(() => {
        if (!analysisResult) {
            return;
        }
        const json = JSON.stringify(analysisResult, null, 2);
        const blob = new Blob([json], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = `cyberllm-log-report-${new Date().toISOString().replace(/[:.]/g, '-')}.json`;
        document.body.appendChild(anchor);
        anchor.click();
        document.body.removeChild(anchor);
        URL.revokeObjectURL(url);
    }, [analysisResult]);

    const statusLabel =
        backendStatus === 'connected'
            ? 'API Connected'
            : backendStatus === 'unreachable'
              ? 'API Unreachable'
              : 'Checking API...';

    const statusDotClass =
        backendStatus === 'connected'
            ? classes.statusDotConnected
            : backendStatus === 'unreachable'
              ? classes.statusDotUnreachable
              : classes.statusDotChecking;

    return (
        <div className={classes.shell} data-testid="security-log-analyst-view">
            {!hideSidebar && (
                <aside className={classes.sidebar} aria-label="CyberLLM Navigation">
                <div>
                    <div className={classes.brandRow}>
                        <div className={classes.brandMark} aria-hidden="true">
                            <ShieldCheckmark20Regular />
                        </div>
                        <div>
                            <div className={classes.brandTitle}>CyberLLM</div>
                            <div className={classes.brandSub}>Security Operations</div>
                        </div>
                    </div>

                    <nav className={classes.navGroup}>
                        <button
                            type="button"
                            className={classes.navButton}
                            onClick={onNavigateToChat}
                            data-testid="sidebar-chat-nav"
                        >
                            <Chat20Regular aria-hidden="true" />
                            <span>Chat</span>
                        </button>
                        <button
                            type="button"
                            className={`${classes.navButton} ${classes.navButtonActive}`}
                            aria-current="page"
                            data-testid="sidebar-log-analyst-nav"
                        >
                            <DocumentSearch20Regular aria-hidden="true" />
                            <span>Security Log Analyst</span>
                        </button>
                        <button
                            type="button"
                            className={`${classes.navButton} ${onNavigateToThreatIntel ? '' : classes.navButtonDisabled}`}
                            disabled={!onNavigateToThreatIntel}
                            onClick={onNavigateToThreatIntel}
                            data-testid="sidebar-threat-intel-nav"
                        >
                            <BookOpen20Regular aria-hidden="true" />
                            <span>Threat Intelligence</span>
                        </button>
                        <button
                            type="button"
                            className={classes.navButton}
                            onClick={() => {
                                setOpenSettingsDialog(true);
                            }}
                            data-testid="sidebar-settings-nav"
                        >
                            <Settings20Regular aria-hidden="true" />
                            <span>Settings</span>
                        </button>
                    </nav>
                </div>

                <div className={classes.sidebarFooter}>
                    Read-only local analysis. Logs are never stored in browser storage, executed, or sent to external
                    services.
                </div>
            </aside>
            )}

            <main className={classes.main}>
                <header className={classes.header}>
                    <div className={classes.headerTitleBlock}>
                        <h1 className={classes.pageTitle}>Security Log Analyst</h1>
                        <p className={classes.pageSubtitle}>
                            Deterministic, read-only triage for synthetic Windows, Linux, and JSON security event logs.
                        </p>
                    </div>

                    <div className={classes.headerActions}>
                        <div className={classes.statusPill} role="status" aria-live="polite" data-testid="backend-status">
                            <span className={statusDotClass} aria-hidden="true" />
                            <span>{statusLabel}</span>
                            <Button
                                appearance="subtle"
                                size="small"
                                icon={<ArrowSync20Regular />}
                                aria-label="Refresh backend connection status"
                                onClick={() => {
                                    void checkHealth();
                                }}
                            />
                        </div>
                        <Button
                            className={classes.secondaryButton}
                            icon={<ArrowLeft20Regular />}
                            onClick={onNavigateToChat}
                            data-testid="back-to-chat-button"
                        >
                            Back to Chat
                        </Button>
                    </div>
                </header>

                <section className={classes.panel} aria-labelledby="log-input-heading">
                    <div className={classes.panelHeader}>
                        <h2 id="log-input-heading" className={classes.panelTitle}>
                            Log Input (Untrusted Data)
                        </h2>
                        <div className={classes.formatTagRow}>
                            <span className={classes.formatTag}>Windows Security Events</span>
                            <span className={classes.formatTag}>Linux Auth Logs</span>
                            <span className={classes.formatTag}>JSON / NDJSON</span>
                        </div>
                    </div>

                    <label htmlFor="raw-log-textarea" className={classes.metaText}>
                        Paste synthetic log records below or load a local text file (max 512 KiB). Review content and
                        click Analyze Logs.
                    </label>
                    <textarea
                        id="raw-log-textarea"
                        data-testid="raw-log-textarea"
                        className={classes.textarea}
                        style={{ marginTop: tokens.spacingVerticalXS }}
                        placeholder="Paste Windows EventID, Linux sshd/sudo, or JSON/NDJSON event records here..."
                        value={rawLog}
                        onChange={(e) => {
                            setRawLog(e.target.value);
                            if (error) {
                                setError(null);
                            }
                        }}
                        spellCheck={false}
                    />

                    <input
                        ref={fileInputRef}
                        type="file"
                        accept=".log,.txt,.json,.ndjson"
                        className={classes.hiddenInput}
                        onChange={handleFileUpload}
                        aria-label="Upload local log file"
                    />

                    <div className={classes.inputControls}>
                        <div className={classes.buttonGroup}>
                            <Button
                                className={classes.secondaryButton}
                                size="small"
                                onClick={() => {
                                    handleLoadSample(SYNTHETIC_WINDOWS_LOG_SAMPLE);
                                }}
                                disabled={isAnalyzing}
                                data-testid="load-windows-sample"
                            >
                                Load Synthetic Windows Sample
                            </Button>
                            <Button
                                className={classes.secondaryButton}
                                size="small"
                                onClick={() => {
                                    handleLoadSample(SYNTHETIC_LINUX_LOG_SAMPLE);
                                }}
                                disabled={isAnalyzing}
                                data-testid="load-linux-sample"
                            >
                                Load Synthetic Linux Sample
                            </Button>
                            <Button
                                className={classes.secondaryButton}
                                size="small"
                                icon={<ArrowUpload20Regular />}
                                onClick={() => {
                                    fileInputRef.current?.click();
                                }}
                                disabled={isAnalyzing}
                            >
                                Load File
                            </Button>
                        </div>

                        <div className={classes.buttonGroup}>
                            <span className={classes.metaText}>
                                {(inputByteCount / 1024).toFixed(1)} / {(MAX_LOG_INPUT_BYTES / 1024).toFixed(0)} KiB
                            </span>
                            <Button
                                className={classes.secondaryButton}
                                icon={<Delete20Regular />}
                                onClick={handleClear}
                                disabled={isAnalyzing || (!rawLog && !analysisResult && !error)}
                                data-testid="clear-log-button"
                            >
                                Clear
                            </Button>
                            <Button
                                className={classes.analyzeButton}
                                appearance="primary"
                                icon={isAnalyzing ? <Spinner size="tiny" /> : <DocumentSearch20Regular />}
                                onClick={() => {
                                    void handleAnalyze();
                                }}
                                disabled={isAnalyzing}
                                data-testid="analyze-log-button"
                            >
                                {isAnalyzing ? 'Analyzing...' : 'Analyze Logs'}
                            </Button>
                        </div>
                    </div>

                    {error && (
                        <div className={classes.errorBanner} role="alert" data-testid="analysis-error-banner">
                            <div style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
                                <Warning20Regular aria-hidden="true" />
                                <span>{error}</span>
                            </div>
                            <Button
                                size="small"
                                appearance="subtle"
                                onClick={() => {
                                    setError(null);
                                }}
                            >
                                Dismiss
                            </Button>
                        </div>
                    )}
                </section>

                {analysisResult && (
                    <>
                        <section aria-label="Analysis Overview">
                            <div className={classes.overviewGrid}>
                                <div className={classes.statCard} data-testid="stat-total-records">
                                    <div className={classes.statLabel}>Total Records</div>
                                    <div className={classes.statValue}>{analysisResult.inputSummary.totalRecords}</div>
                                    <div className={classes.statSub}>
                                        {analysisResult.inputSummary.inputByteLength} bytes
                                    </div>
                                </div>
                                <div className={classes.statCard} data-testid="stat-parsed-records">
                                    <div className={classes.statLabel}>Parsed</div>
                                    <div className={classes.statValue}>{analysisResult.inputSummary.parsedRecords}</div>
                                    {analysisResult.inputSummary.missingTimestampRecords > 0 && (
                                        <div className={classes.statSub}>
                                            {analysisResult.inputSummary.missingTimestampRecords} missing timestamp
                                        </div>
                                    )}
                                </div>
                                <div className={classes.statCard} data-testid="stat-malformed-records">
                                    <div className={classes.statLabel}>Malformed</div>
                                    <div className={classes.statValue}>
                                        {analysisResult.inputSummary.malformedRecords}
                                    </div>
                                    {analysisResult.inputSummary.quarantinedDirectiveRecords > 0 && (
                                        <div className={classes.statSub}>
                                            {analysisResult.inputSummary.quarantinedDirectiveRecords} quarantined
                                        </div>
                                    )}
                                </div>
                                <div className={classes.statCard} data-testid="stat-duplicate-records">
                                    <div className={classes.statLabel}>Duplicates</div>
                                    <div className={classes.statValue}>
                                        {analysisResult.inputSummary.duplicateRecords}
                                    </div>
                                </div>
                                <div className={classes.statCard} data-testid="stat-findings-count">
                                    <div className={classes.statLabel}>Findings</div>
                                    <div className={classes.statValue}>{analysisResult.findings.length}</div>
                                    <div className={classes.statSub}>Deterministic rules</div>
                                </div>
                            </div>
                        </section>

                        <section className={classes.panel} aria-labelledby="executive-summary-heading">
                            <div className={classes.panelHeader}>
                                <h2 id="executive-summary-heading" className={classes.panelTitle}>
                                    Executive Summary
                                </h2>
                                <Button
                                    className={classes.secondaryButton}
                                    size="small"
                                    icon={<DocumentArrowDown20Regular />}
                                    onClick={handleExportJson}
                                    data-testid="export-json-button"
                                >
                                    Export JSON Report
                                </Button>
                            </div>
                            <p className={classes.summaryText} data-testid="executive-summary-text">
                                {analysisResult.executiveSummary}
                            </p>
                        </section>

                        <div className={classes.splitGrid}>
                            <section className={classes.panel} aria-labelledby="findings-heading">
                                <div className={classes.panelHeader}>
                                    <h2 id="findings-heading" className={classes.panelTitle}>
                                        Findings ({analysisResult.findings.length})
                                    </h2>
                                </div>
                                {analysisResult.findings.length === 0 ? (
                                    <div className={classes.emptyState}>
                                        No deterministic detection rules triggered for the submitted records.
                                    </div>
                                ) : (
                                    <div className={classes.findingsList}>
                                        {analysisResult.findings.map((finding) => {
                                            const isSelected = selectedFindingId === finding.findingId;
                                            const sevStyle = getSeverityAppearance(finding.severity);
                                            return (
                                                <button
                                                    key={finding.findingId}
                                                    type="button"
                                                    className={`${classes.findingCard} ${
                                                        isSelected ? classes.findingCardSelected : ''
                                                    }`}
                                                    onClick={() => {
                                                        setSelectedFindingId(finding.findingId);
                                                    }}
                                                    aria-pressed={isSelected}
                                                    data-testid={`finding-card-${finding.findingId}`}
                                                >
                                                    <div className={classes.findingTopRow}>
                                                        <span className={classes.findingIdText}>
                                                            {finding.findingId} · {finding.ruleId}
                                                        </span>
                                                        <Badge
                                                            appearance="outline"
                                                            style={{
                                                                backgroundColor: sevStyle.background,
                                                                borderColor: sevStyle.border,
                                                                color: sevStyle.color,
                                                            }}
                                                        >
                                                            {finding.severity}
                                                        </Badge>
                                                    </div>
                                                    <div className={classes.findingTitle}>{finding.title}</div>
                                                    <p className={classes.findingBody}>{finding.description}</p>
                                                    <div className={classes.findingMetaGrid}>
                                                        <div>
                                                            <strong>Rationale:</strong> {finding.reason}
                                                        </div>
                                                        <div>
                                                            <strong>Confidence &amp; limitations:</strong>{' '}
                                                            {finding.confidenceAndLimitations}
                                                        </div>
                                                        <div>
                                                            <strong>Supporting records:</strong>{' '}
                                                            {finding.supportingRecordIds.join(', ') || 'None'}
                                                        </div>
                                                    </div>
                                                    {finding.recommendedInvestigationSteps.length > 0 && (
                                                        <div>
                                                            <div
                                                                style={{
                                                                    fontSize: '12px',
                                                                    fontWeight: 600,
                                                                    color: '#dce3f2',
                                                                }}
                                                            >
                                                                Recommended investigation steps
                                                            </div>
                                                            <ul className={classes.recommendationList}>
                                                                {finding.recommendedInvestigationSteps.map(
                                                                    (step, idx) => (
                                                                        <li key={idx}>{step}</li>
                                                                    ),
                                                                )}
                                                            </ul>
                                                        </div>
                                                    )}
                                                </button>
                                            );
                                        })}
                                    </div>
                                )}
                            </section>

                            <section className={classes.panel} aria-labelledby="evidence-heading">
                                <div className={classes.panelHeader}>
                                    <h2 id="evidence-heading" className={classes.panelTitle}>
                                        Evidence Viewer
                                        {selectedFinding ? ` — ${selectedFinding.findingId}` : ''}
                                    </h2>
                                </div>
                                {!selectedFinding ? (
                                    <div className={classes.emptyState}>
                                        Select a finding to inspect its original supporting log records.
                                    </div>
                                ) : evidenceEvents.length === 0 ? (
                                    <div className={classes.emptyState}>
                                        No matching records found in the timeline for {selectedFinding.findingId}.
                                    </div>
                                ) : (
                                    <div data-testid="evidence-viewer-list">
                                        {evidenceEvents.map((ev) => (
                                            <article
                                                key={ev.recordId}
                                                className={classes.evidenceCard}
                                                data-testid={`evidence-record-${ev.recordId}`}
                                            >
                                                <div className={classes.evidenceHeader}>
                                                    <span className={classes.mono}>
                                                        {ev.recordId} · Line {ev.lineNumber}
                                                    </span>
                                                    <span>{formatTimestampDisplay(ev.timestamp)}</span>
                                                </div>
                                                <pre className={classes.rawLogPre}>{ev.originalRecord}</pre>
                                                <div className={classes.flagRow}>
                                                    <Badge appearance="tint">{ev.platform}</Badge>
                                                    <Badge appearance="outline">{ev.parsingStatus}</Badge>
                                                    {ev.isDuplicate && (
                                                        <Badge appearance="tint" color="warning">
                                                            Duplicate
                                                            {ev.duplicateOfRecordId
                                                                ? ` of ${ev.duplicateOfRecordId}`
                                                                : ''}
                                                        </Badge>
                                                    )}
                                                    {ev.containedQuarantinedDirective && (
                                                        <Badge appearance="tint" color="danger">
                                                            Directive Quarantined
                                                        </Badge>
                                                    )}
                                                    {ev.hasContradictoryDescription && (
                                                        <Badge appearance="tint" color="warning">
                                                            Contradictory Description
                                                        </Badge>
                                                    )}
                                                </div>
                                            </article>
                                        ))}
                                    </div>
                                )}
                            </section>
                        </div>

                        <section className={classes.panel} aria-labelledby="timeline-heading">
                            <div className={classes.panelHeader}>
                                <h2 id="timeline-heading" className={classes.panelTitle}>
                                    Event Timeline ({analysisResult.timeline.length})
                                </h2>
                            </div>
                            {analysisResult.timeline.length === 0 ? (
                                <div className={classes.emptyState}>No events present in report timeline.</div>
                            ) : (
                                <div className={classes.tableWrap}>
                                    <table className={classes.timelineTable} data-testid="event-timeline-table">
                                        <thead>
                                            <tr>
                                                <th className={classes.th}>Record</th>
                                                <th className={classes.th}>Timestamp</th>
                                                <th className={classes.th}>Platform</th>
                                                <th className={classes.th}>Event ID</th>
                                                <th className={classes.th}>Description</th>
                                                <th className={classes.th}>Status</th>
                                            </tr>
                                        </thead>
                                        <tbody>
                                            {analysisResult.timeline.map((ev) => {
                                                const isHighlighted = highlightedRecordIds.has(ev.recordId);
                                                return (
                                                    <tr
                                                        key={ev.recordId}
                                                        className={
                                                            isHighlighted ? classes.timelineRowHighlighted : undefined
                                                        }
                                                        data-highlighted={isHighlighted ? 'true' : 'false'}
                                                    >
                                                        <td className={`${classes.td} ${classes.mono}`}>
                                                            {ev.recordId}
                                                        </td>
                                                        <td className={`${classes.td} ${classes.mono}`}>
                                                            {formatTimestampDisplay(ev.timestamp)}
                                                        </td>
                                                        <td className={classes.td}>{ev.platform}</td>
                                                        <td className={`${classes.td} ${classes.mono}`}>
                                                            {ev.eventId ?? '—'}
                                                        </td>
                                                        <td className={classes.td}>{ev.description}</td>
                                                        <td className={classes.td}>
                                                            <Badge appearance="outline">{ev.parsingStatus}</Badge>
                                                        </td>
                                                    </tr>
                                                );
                                            })}
                                        </tbody>
                                    </table>
                                </div>
                            )}
                        </section>

                        {(analysisResult.uncertaintiesAndLimitations.length > 0 ||
                            analysisResult.relevantKnowledgeBaseReferences.length > 0) && (
                            <section className={classes.panel} aria-labelledby="limitations-heading">
                                <h2 id="limitations-heading" className={classes.panelTitle}>
                                    Uncertainties, Limitations &amp; References
                                </h2>
                                {analysisResult.uncertaintiesAndLimitations.length > 0 && (
                                    <ul className={classes.limitationsList}>
                                        {analysisResult.uncertaintiesAndLimitations.map((item, idx) => (
                                            <li key={idx}>{item}</li>
                                        ))}
                                    </ul>
                                )}
                                {analysisResult.relevantKnowledgeBaseReferences.length > 0 && (
                                    <div className={classes.kbRow}>
                                        {analysisResult.relevantKnowledgeBaseReferences.map((ref) => (
                                            <Badge key={ref} appearance="tint">
                                                {ref}
                                            </Badge>
                                        ))}
                                    </div>
                                )}
                            </section>
                        )}

                        <MitreMappingSection analysisReport={analysisResult} />
                        <IncidentReportSection analysisReport={analysisResult} />
                    </>
                )}

                {!analysisResult && !isAnalyzing && (
                    <section className={classes.panel} aria-label="Empty Analysis State">
                        <div className={classes.emptyState}>
                            Paste synthetic security logs or click one of the sample buttons above, then press{' '}
                            <strong>Analyze Logs</strong> to generate a deterministic investigation report.
                        </div>
                    </section>
                )}
            </main>

            <SettingsDialog
                open={openSettingsDialog}
                closeDialog={() => {
                    setOpenSettingsDialog(false);
                }}
            />
        </div>
    );
};

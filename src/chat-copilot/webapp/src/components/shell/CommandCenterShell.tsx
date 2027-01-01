// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { makeStyles, shorthands } from '@fluentui/react-components';
import {
    BookOpen20Regular,
    ChartMultiple20Regular,
    Chat20Regular,
    DocumentSearch20Regular,
    ShieldCheckmark20Regular,
} from '@fluentui/react-icons';
import * as React from 'react';
import { LogAnalysisService } from '../../libs/services/LogAnalysisService';

export type CommandCenterView = 'chat' | 'logAnalyst' | 'threatIntel' | 'evaluations';

const VIEW_META: Record<CommandCenterView, { title: string; route: string }> = {
    chat: { title: 'Chat Copilot', route: '#/chat' },
    logAnalyst: { title: 'SOC Log Analyst', route: '#/logs' },
    threatIntel: { title: 'Threat Intelligence', route: '#/threat-intel' },
    evaluations: { title: 'Evaluation Center', route: '#/evaluations' },
};

const useClasses = makeStyles({
    shell: {
        display: 'grid',
        gridTemplateColumns: '248px minmax(0, 1fr)',
        height: '100vh',
        width: '100%',
        backgroundColor: '#0a0b10',
        color: '#f4f5fb',
        ...shorthands.overflow('hidden'),
        backgroundImage:
            'radial-gradient(ellipse 55% 40% at 88% 4%, rgba(139, 92, 246, 0.16), transparent 65%), radial-gradient(ellipse 35% 30% at 72% 18%, rgba(236, 72, 153, 0.06), transparent 60%)',
        '@media (max-width: 900px)': {
            gridTemplateColumns: '1fr',
            gridTemplateRows: 'auto minmax(0, 1fr)',
        },
    },
    sidebar: {
        backgroundColor: '#0e0f16',
        ...shorthands.borderRight('1px', 'solid', 'rgba(255, 255, 255, 0.08)'),
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.padding('16px', '14px'),
        ...shorthands.gap('14px'),
        height: '100%',
        boxSizing: 'border-box',
        overflowY: 'auto',
        '@media (max-width: 900px)': {
            height: 'auto',
            ...shorthands.borderRight('none'),
            ...shorthands.borderBottom('1px', 'solid', 'rgba(255, 255, 255, 0.08)'),
            ...shorthands.padding('10px', '14px'),
            ...shorthands.gap('10px'),
        },
    },
    brand: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('10px'),
        ...shorthands.padding('2px', '4px'),
    },
    brandOrb: {
        width: '32px',
        height: '32px',
        ...shorthands.borderRadius('999px'),
        backgroundImage: 'radial-gradient(circle at 35% 30%, #f5d0fe 0%, #a78bfa 35%, #5b21b6 75%, #1e1b4b 100%)',
        boxShadow: '0 0 18px rgba(167, 139, 250, 0.45)',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        color: '#ffffff',
        flexShrink: 0,
    },
    brandName: {
        fontSize: '15px',
        fontWeight: 700,
        letterSpacing: '-0.02em',
        color: '#f4f5fb',
    },
    brandSub: {
        fontSize: '10px',
        color: '#6c738a',
        textTransform: 'uppercase',
        letterSpacing: '0.08em',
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
    navLabel: {
        fontSize: '10px',
        fontWeight: 600,
        color: '#6c738a',
        textTransform: 'uppercase',
        letterSpacing: '0.09em',
        ...shorthands.padding('6px', '10px', '2px', '10px'),
        '@media (max-width: 900px)': {
            display: 'none',
        },
    },
    navButton: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('10px'),
        width: '100%',
        ...shorthands.padding('9px', '11px'),
        ...shorthands.borderRadius('10px'),
        ...shorthands.border('1px', 'solid', 'transparent'),
        backgroundColor: 'transparent',
        color: '#a1a7bc',
        fontSize: '13px',
        fontWeight: 500,
        cursor: 'pointer',
        textAlign: 'left',
        transitionProperty: 'background-color, color, border-color',
        transitionDuration: '180ms',
        ':hover': {
            backgroundColor: 'rgba(255, 255, 255, 0.04)',
            color: '#f4f5fb',
        },
        ':focus-visible': {
            ...shorthands.outline('2px', 'solid', '#a78bfa'),
            outlineOffset: '2px',
        },
        '@media (max-width: 900px)': {
            width: 'auto',
            ...shorthands.padding('7px', '10px'),
            fontSize: '12px',
        },
    },
    navButtonActive: {
        color: '#ffffff',
        backgroundImage: 'linear-gradient(90deg, rgba(139, 92, 246, 0.24), rgba(96, 165, 250, 0.08))',
        ...shorthands.borderColor('rgba(167, 139, 250, 0.36)'),
    },
    sidebarFooter: {
        marginTop: 'auto',
        '@media (max-width: 900px)': {
            display: 'none',
        },
    },
    engineCard: {
        backgroundImage: 'linear-gradient(155deg, rgba(139, 92, 246, 0.14), rgba(20, 22, 34, 0.92))',
        ...shorthands.border('1px', 'solid', 'rgba(167, 139, 250, 0.24)'),
        ...shorthands.borderRadius('12px'),
        ...shorthands.padding('12px'),
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.gap('6px'),
    },
    engineHead: {
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
        fontSize: '11px',
        fontWeight: 600,
        color: '#e6e8f4',
    },
    engineMeta: {
        fontSize: '11px',
        color: '#a1a7bc',
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        lineHeight: '16px',
    },
    enginePill: {
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        ...shorthands.padding('4px', '8px'),
        ...shorthands.borderRadius('8px'),
        fontSize: '11px',
        backgroundColor: 'rgba(52, 211, 153, 0.08)',
        ...shorthands.border('1px', 'solid', 'rgba(52, 211, 153, 0.24)'),
        color: '#a7f3d0',
    },
    main: {
        display: 'flex',
        flexDirection: 'column',
        minWidth: 0,
        height: '100%',
        ...shorthands.overflow('hidden'),
    },
    topbar: {
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
        ...shorthands.gap('12px'),
        ...shorthands.padding('10px', '20px'),
        minHeight: '50px',
        ...shorthands.borderBottom('1px', 'solid', 'rgba(255, 255, 255, 0.08)'),
        backgroundColor: 'rgba(10, 11, 16, 0.78)',
        backdropFilter: 'blur(12px)',
        flexShrink: 0,
    },
    topbarLeft: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('10px'),
        minWidth: 0,
    },
    topbarTitle: {
        fontSize: '15px',
        fontWeight: 600,
        color: '#f4f5fb',
        whiteSpace: 'nowrap',
        ...shorthands.overflow('hidden'),
        textOverflow: 'ellipsis',
        ...shorthands.margin(0),
    },
    topbarRoute: {
        fontSize: '11.5px',
        color: '#6c738a',
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        '@media (max-width: 744px)': {
            display: 'none',
        },
    },
    topbarRight: {
        display: 'flex',
        alignItems: 'center',
        ...shorthands.gap('8px'),
        flexShrink: 0,
    },
    statusChip: {
        display: 'inline-flex',
        alignItems: 'center',
        ...shorthands.gap('6px'),
        ...shorthands.padding('4px', '10px'),
        ...shorthands.borderRadius('999px'),
        fontSize: '11px',
        fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
        ...shorthands.border('1px', 'solid', 'rgba(255, 255, 255, 0.12)'),
        backgroundColor: 'rgba(255, 255, 255, 0.03)',
        color: '#a1a7bc',
        '@media (max-width: 744px)': {
            display: 'none',
        },
    },
    statusOk: {
        ...shorthands.borderColor('rgba(52, 211, 153, 0.30)'),
        backgroundColor: 'rgba(52, 211, 153, 0.08)',
        color: '#6ee7b7',
    },
    statusWarn: {
        ...shorthands.borderColor('rgba(248, 113, 113, 0.34)'),
        backgroundColor: 'rgba(239, 68, 68, 0.10)',
        color: '#fca5a5',
    },
    content: {
        flexGrow: 1,
        minHeight: 0,
        width: '100%',
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.overflow('hidden'),
    },
});

export interface ICommandCenterShellProps {
    activeView: CommandCenterView;
    onSelectView: (view: CommandCenterView) => void;
    showNavigation: boolean;
    headerTitle?: string;
    headerLeftActions?: React.ReactNode;
    headerRightActions?: React.ReactNode;
    children: React.ReactNode;
}

export const CommandCenterShell: React.FC<ICommandCenterShellProps> = ({
    activeView,
    onSelectView,
    showNavigation,
    headerTitle,
    headerLeftActions,
    headerRightActions,
    children,
}) => {
    const classes = useClasses();
    const [healthState, setHealthState] = React.useState<'checking' | 'connected' | 'unreachable'>('checking');

    React.useEffect(() => {
        if (!showNavigation) {
            return;
        }
        let cancelled = false;
        const svc = new LogAnalysisService();
        void svc.checkBackendHealth().then((ok) => {
            if (!cancelled) {
                setHealthState(ok ? 'connected' : 'unreachable');
            }
        });
        return () => {
            cancelled = true;
        };
    }, [showNavigation]);

    const currentMeta = VIEW_META[activeView];

    return (
        <div className={classes.shell} data-testid="command-center-shell">
            <a className="cs-skip-link" href="#cs-main-content">
                Skip to main content
            </a>
            <aside className={classes.sidebar} aria-label="CyberSage AI Navigation">
                <div className={classes.brand}>
                    <div className={classes.brandOrb} aria-hidden="true">
                        <ShieldCheckmark20Regular />
                    </div>
                    <div>
                        <div className={classes.brandName}>CyberSage AI</div>
                        <div className={classes.brandSub}>Command Center</div>
                    </div>
                </div>

                {showNavigation && (
                    <nav className={classes.navGroup} aria-label="Workspaces">
                        <div className={classes.navLabel}>Workspace</div>
                        <button
                            type="button"
                            className={`${classes.navButton} ${activeView === 'chat' ? classes.navButtonActive : ''}`}
                            aria-current={activeView === 'chat' ? 'page' : undefined}
                            data-testid="shell-nav-chat"
                            onClick={() => {
                                onSelectView('chat');
                            }}
                        >
                            <Chat20Regular aria-hidden="true" />
                            <span>Chat Copilot</span>
                        </button>
                        <button
                            type="button"
                            className={`${classes.navButton} ${
                                activeView === 'logAnalyst' ? classes.navButtonActive : ''
                            }`}
                            aria-current={activeView === 'logAnalyst' ? 'page' : undefined}
                            data-testid="openLogAnalystButton"
                            onClick={() => {
                                onSelectView('logAnalyst');
                            }}
                        >
                            <DocumentSearch20Regular aria-hidden="true" />
                            <span>SOC Log Analyst</span>
                        </button>
                        <button
                            type="button"
                            className={`${classes.navButton} ${
                                activeView === 'threatIntel' ? classes.navButtonActive : ''
                            }`}
                            aria-current={activeView === 'threatIntel' ? 'page' : undefined}
                            data-testid="openThreatIntelButton"
                            onClick={() => {
                                onSelectView('threatIntel');
                            }}
                        >
                            <BookOpen20Regular aria-hidden="true" />
                            <span>Threat Intelligence</span>
                        </button>
                        <button
                            type="button"
                            className={`${classes.navButton} ${
                                activeView === 'evaluations' ? classes.navButtonActive : ''
                            }`}
                            aria-current={activeView === 'evaluations' ? 'page' : undefined}
                            data-testid="openEvaluationsButton"
                            onClick={() => {
                                onSelectView('evaluations');
                            }}
                        >
                            <ChartMultiple20Regular aria-hidden="true" />
                            <span>Evaluation Center</span>
                        </button>
                    </nav>
                )}

                <div className={classes.sidebarFooter}>
                    <div className={classes.engineCard}>
                        <div className={classes.engineHead}>
                            <span>Local Inference</span>
                            <span style={{ color: '#34d399', fontFamily: 'monospace', fontSize: '10px' }}>● LOCAL</span>
                        </div>
                        <div className={classes.engineMeta}>
                            Evidence-gated RAG
                            <br />
                            Zero external API keys
                        </div>
                        <div className={classes.enginePill}>Defensive • Read-Only</div>
                    </div>
                </div>
            </aside>

            <div className={classes.main}>
                <header className={classes.topbar}>
                    <div className={classes.topbarLeft}>
                        {headerLeftActions}
                        <h1 className={classes.topbarTitle}>
                            {headerTitle && headerTitle.trim() !== '' ? headerTitle : currentMeta.title}
                        </h1>
                        <span className={classes.topbarRoute}>{currentMeta.route}</span>
                    </div>
                    <div className={classes.topbarRight}>
                        {showNavigation && (
                            <span
                                className={`${classes.statusChip} ${
                                    healthState === 'connected'
                                        ? classes.statusOk
                                        : healthState === 'unreachable'
                                          ? classes.statusWarn
                                          : ''
                                }`}
                                data-testid="shell-health-badge"
                            >
                                {healthState === 'connected'
                                    ? '● /healthz: Healthy'
                                    : healthState === 'unreachable'
                                      ? '● /healthz: Unreachable'
                                      : 'Checking API...'}
                            </span>
                        )}
                        {headerRightActions}
                    </div>
                </header>
                <main id="cs-main-content" className={classes.content}>
                    {children}
                </main>
            </div>
        </div>
    );
};

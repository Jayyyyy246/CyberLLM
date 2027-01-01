// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import {
    BrandVariants,
    GriffelStyle,
    Theme,
    createDarkTheme,
    createLightTheme,
    makeStyles,
    shorthands,
    themeToTokensObject,
    tokens,
} from '@fluentui/react-components';

export const semanticKernelBrandRamp: BrandVariants = {
    10: '#07040F',
    20: '#150C2B',
    30: '#241447',
    40: '#331B66',
    50: '#45248A',
    60: '#5B21B6',
    70: '#6D28D9',
    80: '#7C3AED',
    90: '#8B5CF6',
    100: '#A78BFA',
    110: '#B59DFB',
    120: '#C4B5FD',
    130: '#D4C9FE',
    140: '#E2DCFF',
    150: '#EFEAFF',
    160: '#F6F3FF',
};

export const semanticKernelLightTheme: Theme & { colorMeBackground: string } = {
    ...createLightTheme(semanticKernelBrandRamp),
    colorMeBackground: '#eef2ff',
};

export const semanticKernelDarkTheme: Theme & { colorMeBackground: string } = {
    ...createDarkTheme(semanticKernelBrandRamp),
    colorNeutralBackground1: '#0A0B10',
    colorNeutralBackground2: '#0E0F16',
    colorNeutralBackground3: '#12141E',
    colorNeutralBackground4: '#181B29',
    colorNeutralStroke1: '#23283D',
    colorNeutralStroke2: '#1B2032',
    colorNeutralForeground1: '#F4F5FB',
    colorNeutralForeground2: '#B4B9CD',
    colorNeutralForeground3: '#8890A8',
    colorBrandBackground: '#7C3AED',
    colorBrandBackgroundHover: '#8B5CF6',
    colorBrandBackgroundPressed: '#6D28D9',
    colorMeBackground: '#1C1830',
};

export const customTokens = themeToTokensObject(semanticKernelLightTheme);

export const Breakpoints = {
    small: (style: GriffelStyle): Record<string, GriffelStyle> => {
        return { '@media (max-width: 744px)': style };
    },
};

export const ScrollBarStyles: GriffelStyle = {
    overflowY: 'auto',
    '&:hover': {
        '&::-webkit-scrollbar-thumb': {
            backgroundColor: tokens.colorScrollbarOverlay,
            visibility: 'visible',
        },
        '&::-webkit-scrollbar-track': {
            backgroundColor: tokens.colorNeutralBackground1,
            WebkitBoxShadow: 'inset 0 0 5px rgba(0, 0, 0, 0.1)',
            visibility: 'visible',
        },
    },
};

export const SharedStyles: Record<string, GriffelStyle> = {
    scroll: {
        height: '100%',
        ...ScrollBarStyles,
    },
    overflowEllipsis: {
        ...shorthands.overflow('hidden'),
        textOverflow: 'ellipsis',
        whiteSpace: 'nowrap',
    },
};

export const useSharedClasses = makeStyles({
    informativeView: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.padding('80px'),
        alignItems: 'center',
        ...shorthands.gap(tokens.spacingVerticalXL),
        marginTop: tokens.spacingVerticalXXXL,
    },
});

export const useDialogClasses = makeStyles({
    surface: {
        paddingRight: tokens.spacingVerticalXS,
    },
    content: {
        display: 'flex',
        flexDirection: 'column',
        ...shorthands.overflow('hidden'),
        width: '100%',
    },
    paragraphs: {
        marginTop: tokens.spacingHorizontalS,
    },
    innerContent: {
        height: '100%',
        ...SharedStyles.scroll,
        paddingRight: tokens.spacingVerticalL,
    },
    text: {
        whiteSpace: 'pre-wrap',
        textOverflow: 'wrap',
    },
    footer: {
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'flex-start',
        minWidth: '175px',
    },
});

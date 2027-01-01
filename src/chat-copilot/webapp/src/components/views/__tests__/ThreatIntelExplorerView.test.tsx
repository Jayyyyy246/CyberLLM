// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { FluentProvider } from '@fluentui/react-components';
import * as React from 'react';
import { createRoot, Root } from 'react-dom/client';
import { act } from 'react-dom/test-utils';
import { ThreatIntelAskResponse } from '../../../libs/models/ThreatIntel';
import { ThreatIntelService, ThreatIntelServiceError } from '../../../libs/services/ThreatIntelService';
import { semanticKernelDarkTheme } from '../../../styles';
import { ThreatIntelExplorerView } from '../ThreatIntelExplorerView';

jest.mock('@azure/msal-react', () => ({
    useMsal: () => ({ instance: {}, inProgress: 'none' }),
}));

const sampleResponse: ThreatIntelAskResponse = {
    answer: 'Event ID 4625 logs failed sign-ins <script>alert(1)</script>.',
    evidenceStatus: 'Sufficient',
    retrievalMode: 'Hybrid',
    embeddingModel: 'nomic-embed-text',
    catalogueVersion: 'TI-KB-2026.12-1.0.0',
    retrievedDocuments: [],
    verifiedCitations: [
        {
            documentId: 'TI-DOC-006',
            title: 'Windows Security Event Auditing Guide',
            category: 'Windows security events',
            version: '1.0.0',
            primarySourceName: 'Microsoft Learn — Security Auditing',
            sourceUrl: 'https://learn.microsoft.com/en-us/windows/security/',
            publicationDate: null,
            relevanceScore: 0.91,
            lexicalScore: 0.88,
            semanticScore: 0.93,
            combinedScore: 0.91,
            snippet: 'Event ID 4625 logs failed sign-ins.',
        },
    ],
    limitations: ['Local curated knowledge base only.'],
    catalogueWarnings: [],
    fabricatedAttributionWarnings: [],
    quarantinedDirectiveCount: 0,
    usedLocalLlm: false,
    isReadOnly: true,
};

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

describe('ThreatIntelExplorerView', () => {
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

    const renderView = async (service: ThreatIntelService) => {
        await act(async () => {
            root.render(
                <FluentProvider theme={semanticKernelDarkTheme}>
                    <ThreatIntelExplorerView onNavigateToChat={jest.fn()} service={service} />
                </FluentProvider>,
            );
            await Promise.resolve();
        });
    };

    const q = (testId: string): HTMLElement | null => container.querySelector(`[data-testid="${testId}"]`);

    it('validates empty question before calling backend', async () => {
        const ask = jest.fn();
        await renderView({ ask } as unknown as ThreatIntelService);

        await act(async () => {
            q('ti-ask-button')?.click();
            await Promise.resolve();
        });

        expect(ask).not.toHaveBeenCalled();
        expect(q('ti-error-banner')?.textContent).toContain('Please enter a defensive cybersecurity question');
    });

    it('renders grounded answer, evidence status, verified citations, and escapes HTML safely', async () => {
        const ask = jest.fn().mockResolvedValue(sampleResponse);
        await renderView({ ask } as unknown as ThreatIntelService);

        act(() => {
            setTextareaValue(q('ti-question-input') as HTMLTextAreaElement, 'Windows event ID 4625');
        });
        await act(async () => {
            q('ti-ask-button')?.click();
            await Promise.resolve();
        });

        expect(q('ti-evidence-status')?.textContent).toContain('Sufficient');
        expect(q('ti-retrieval-mode')?.textContent).toContain('Hybrid');
        expect(q('ti-source-TI-DOC-006')?.textContent).toContain('Sem: 93%');
        expect(q('ti-source-TI-DOC-006')?.textContent).toContain('Windows Security Event Auditing Guide');
        expect(q('ti-answer-text')?.textContent).toContain('<script>alert(1)</script>');
        expect(container.querySelectorAll('script').length).toBe(0);
    });

    it('displays API validation errors cleanly', async () => {
        const ask = jest.fn().mockRejectedValue(new ThreatIntelServiceError('question is required.', 400, false));
        await renderView({ ask } as unknown as ThreatIntelService);

        act(() => {
            setTextareaValue(q('ti-question-input') as HTMLTextAreaElement, 'test');
        });
        await act(async () => {
            q('ti-ask-button')?.click();
            await Promise.resolve();
        });

        expect(q('ti-error-banner')?.textContent).toContain('question is required.');
    });

    it('clears state when clicking Clear', async () => {
        const ask = jest.fn().mockResolvedValue(sampleResponse);
        await renderView({ ask } as unknown as ThreatIntelService);

        act(() => {
            setTextareaValue(q('ti-question-input') as HTMLTextAreaElement, 'MITRE');
        });
        await act(async () => {
            q('ti-ask-button')?.click();
            await Promise.resolve();
        });
        expect(q('ti-answer-panel')).not.toBeNull();

        act(() => {
            q('ti-clear-button')?.click();
        });
        expect(q('ti-answer-panel')).toBeNull();
    });
});

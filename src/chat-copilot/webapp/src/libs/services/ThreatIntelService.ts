// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import {
    ThreatIntelAskRequest,
    ThreatIntelAskResponse,
    ThreatIntelCatalogueSummary,
    ThreatIntelStatusResponse,
} from '../models/ThreatIntel';
import { BackendServiceUrl, BaseService } from './BaseService';

interface ErrorEnvelope {
    errors?: string[];
}

export class ThreatIntelServiceError extends Error {
    public readonly statusCode: number | null;
    public readonly isNetworkError: boolean;

    constructor(message: string, statusCode: number | null = null, isNetworkError = false) {
        super(message);
        this.name = 'ThreatIntelServiceError';
        this.statusCode = statusCode;
        this.isNetworkError = isNetworkError;
    }
}

export class ThreatIntelService extends BaseService {
    constructor(serviceUrl: string = BackendServiceUrl) {
        super(serviceUrl);
    }

    public readonly getStatus = async (accessToken?: string): Promise<ThreatIntelStatusResponse> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const response = await fetch(new URL(`${baseUrl}threat-intelligence/status`), {
            credentials: 'include',
            method: 'GET',
            headers,
        });
        if (!response.ok) {
            throw new ThreatIntelServiceError(`Failed to load status (HTTP ${response.status}).`, response.status);
        }
        return (await response.json()) as ThreatIntelStatusResponse;
    };

    public readonly getCatalogue = async (accessToken?: string): Promise<ThreatIntelCatalogueSummary> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const response = await fetch(new URL(`${baseUrl}threat-intelligence/catalogue`), {
            credentials: 'include',
            method: 'GET',
            headers,
        });
        if (!response.ok) {
            throw new ThreatIntelServiceError(`Failed to load catalogue (HTTP ${response.status}).`, response.status);
        }
        return (await response.json()) as ThreatIntelCatalogueSummary;
    };

    public readonly ask = async (
        request: ThreatIntelAskRequest,
        accessToken?: string,
    ): Promise<ThreatIntelAskResponse> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        headers.append('Content-Type', 'application/json');

        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        let response: Response;
        try {
            response = await fetch(new URL(`${baseUrl}threat-intelligence/ask`), {
                credentials: 'include',
                method: 'POST',
                headers,
                body: JSON.stringify(request),
            });
        } catch {
            throw new ThreatIntelServiceError(
                'Unable to reach the CyberLLM backend for Threat Intelligence queries.',
                null,
                true,
            );
        }

        if (!response.ok) {
            const text = await response.text().catch(() => '');
            if (response.status === 400) {
                let details = '';
                if (text) {
                    try {
                        const parsed = JSON.parse(text) as ErrorEnvelope;
                        if (Array.isArray(parsed.errors) && parsed.errors.length > 0) {
                            details = parsed.errors.join(' ');
                        }
                    } catch {
                        details = text.trim();
                    }
                }
                throw new ThreatIntelServiceError(
                    details || 'Question was rejected by validation.',
                    400,
                    false,
                );
            }
            throw new ThreatIntelServiceError(
                `Threat intelligence query failed (HTTP ${response.status}).`,
                response.status,
                false,
            );
        }

        const raw = await response.text();
        if (!raw.trim()) {
            throw new ThreatIntelServiceError('Backend returned an empty response.', response.status);
        }

        try {
            return JSON.parse(raw) as ThreatIntelAskResponse;
        } catch {
            throw new ThreatIntelServiceError('Backend returned invalid JSON.', response.status);
        }
    };
}

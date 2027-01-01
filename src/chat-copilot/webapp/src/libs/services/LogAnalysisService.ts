// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { LogAnalysisReport, LogAnalysisRequest } from '../models/LogAnalysis';
import { BackendServiceUrl, BaseService } from './BaseService';

interface ErrorEnvelope {
    errors?: string[];
}

export class LogAnalysisServiceError extends Error {
    public readonly statusCode: number | null;
    public readonly isNetworkError: boolean;

    constructor(message: string, statusCode: number | null = null, isNetworkError = false) {
        super(message);
        this.name = 'LogAnalysisServiceError';
        this.statusCode = statusCode;
        this.isNetworkError = isNetworkError;
    }
}

export class LogAnalysisService extends BaseService {
    constructor(serviceUrl: string = BackendServiceUrl) {
        super(serviceUrl);
    }

    public readonly analyzeLogs = async (rawLog: string, accessToken?: string): Promise<LogAnalysisReport> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        headers.append('Content-Type', 'application/json');

        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const requestUrl = new URL(`${baseUrl}logs/analyze`);
        const payload: LogAnalysisRequest = { rawLog };

        let response: Response;
        try {
            response = await fetch(requestUrl, {
                credentials: 'include',
                method: 'POST',
                headers,
                body: JSON.stringify(payload),
            });
        } catch {
            throw new LogAnalysisServiceError(
                'Unable to reach the CyberLLM backend. Verify that the API server is running and accessible.',
                null,
                true,
            );
        }

        if (!response.ok) {
            const responseText = await response.text().catch(() => '');
            if (response.status === 400) {
                let serverDetails = '';
                if (responseText) {
                    try {
                        const parsed = JSON.parse(responseText) as ErrorEnvelope;
                        if (Array.isArray(parsed.errors) && parsed.errors.length > 0) {
                            serverDetails = parsed.errors.join(' ');
                        }
                    } catch {
                        serverDetails = responseText.trim();
                    }
                }
                throw new LogAnalysisServiceError(
                    serverDetails || 'The submitted log input was rejected by validation.',
                    400,
                    false,
                );
            }

            if (response.status >= 500) {
                throw new LogAnalysisServiceError(
                    `The backend encountered an internal error (HTTP ${response.status}). Please retry or check server logs.`,
                    response.status,
                    false,
                );
            }

            throw new LogAnalysisServiceError(
                `Request failed with HTTP ${response.status}${response.statusText ? ` ${response.statusText}` : ''}.`,
                response.status,
                false,
            );
        }

        const rawBody = await response.text();
        if (!rawBody.trim()) {
            throw new LogAnalysisServiceError(
                'The backend returned an empty response instead of an analysis report.',
                response.status,
                false,
            );
        }

        try {
            return JSON.parse(rawBody) as LogAnalysisReport;
        } catch {
            throw new LogAnalysisServiceError(
                'The backend returned an invalid JSON response.',
                response.status,
                false,
            );
        }
    };

    public readonly checkBackendHealth = async (): Promise<boolean> => {
        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const healthUrl = new URL(`${baseUrl}healthz`);

        try {
            const response = await fetch(healthUrl, {
                credentials: 'include',
                method: 'GET',
            });
            return response.ok;
        } catch {
            return false;
        }
    };
}

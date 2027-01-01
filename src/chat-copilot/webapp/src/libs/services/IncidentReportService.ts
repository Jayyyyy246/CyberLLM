// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { IncidentReport, IncidentReportRequest } from '../models/IncidentReport';
import { BackendServiceUrl, BaseService } from './BaseService';

interface ErrorEnvelope {
    errors?: string[];
}

export class IncidentReportServiceError extends Error {
    public readonly statusCode: number | null;
    public readonly isNetworkError: boolean;

    constructor(message: string, statusCode: number | null = null, isNetworkError = false) {
        super(message);
        this.name = 'IncidentReportServiceError';
        this.statusCode = statusCode;
        this.isNetworkError = isNetworkError;
    }
}

export class IncidentReportService extends BaseService {
    constructor(serviceUrl: string = BackendServiceUrl) {
        super(serviceUrl);
    }

    public readonly generateReport = async (
        request: IncidentReportRequest,
        accessToken?: string,
    ): Promise<IncidentReport> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        headers.append('Content-Type', 'application/json');

        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const requestUrl = new URL(`${baseUrl}incidents/report`);

        let response: Response;
        try {
            response = await fetch(requestUrl, {
                credentials: 'include',
                method: 'POST',
                headers,
                body: JSON.stringify(request),
            });
        } catch {
            throw new IncidentReportServiceError(
                'Unable to reach the CyberLLM backend to generate the incident report.',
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
                throw new IncidentReportServiceError(
                    serverDetails || 'The incident report request was rejected by validation.',
                    400,
                    false,
                );
            }

            if (response.status >= 500) {
                throw new IncidentReportServiceError(
                    `The backend encountered an internal error (HTTP ${response.status}) while generating the report.`,
                    response.status,
                    false,
                );
            }

            throw new IncidentReportServiceError(
                `Report generation failed with HTTP ${response.status}${response.statusText ? ` ${response.statusText}` : ''}.`,
                response.status,
                false,
            );
        }

        const rawBody = await response.text();
        if (!rawBody.trim()) {
            throw new IncidentReportServiceError(
                'The backend returned an empty response instead of an incident report.',
                response.status,
                false,
            );
        }

        try {
            return JSON.parse(rawBody) as IncidentReport;
        } catch {
            throw new IncidentReportServiceError(
                'The backend returned an invalid JSON incident report.',
                response.status,
                false,
            );
        }
    };
}

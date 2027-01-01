// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { MitreMappingRequest, MitreMappingResult } from '../models/MitreMapping';
import { BackendServiceUrl, BaseService } from './BaseService';

interface ErrorEnvelope {
    errors?: string[];
}

export class MitreMappingServiceError extends Error {
    public readonly statusCode: number | null;
    public readonly isNetworkError: boolean;

    constructor(message: string, statusCode: number | null = null, isNetworkError = false) {
        super(message);
        this.name = 'MitreMappingServiceError';
        this.statusCode = statusCode;
        this.isNetworkError = isNetworkError;
    }
}

export class MitreMappingService extends BaseService {
    constructor(serviceUrl: string = BackendServiceUrl) {
        super(serviceUrl);
    }

    public readonly mapToMitre = async (
        request: MitreMappingRequest,
        accessToken?: string,
    ): Promise<MitreMappingResult> => {
        const headers = new Headers(
            accessToken
                ? {
                      Authorization: `Bearer ${accessToken}`,
                  }
                : undefined,
        );
        headers.append('Content-Type', 'application/json');

        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        const requestUrl = new URL(`${baseUrl}mitre/map`);

        let response: Response;
        try {
            response = await fetch(requestUrl, {
                credentials: 'include',
                method: 'POST',
                headers,
                body: JSON.stringify(request),
            });
        } catch {
            throw new MitreMappingServiceError(
                'Unable to reach the CyberLLM backend to generate MITRE ATT&CK mappings.',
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
                throw new MitreMappingServiceError(
                    serverDetails || 'The MITRE mapping request was rejected by validation.',
                    400,
                    false,
                );
            }

            if (response.status >= 500) {
                throw new MitreMappingServiceError(
                    `The backend encountered an internal error (HTTP ${response.status}) during ATT&CK mapping.`,
                    response.status,
                    false,
                );
            }

            throw new MitreMappingServiceError(
                `MITRE mapping request failed with HTTP ${response.status}.`,
                response.status,
                false,
            );
        }

        const rawBody = await response.text();
        if (!rawBody.trim()) {
            throw new MitreMappingServiceError('The backend returned an empty MITRE mapping response.', response.status);
        }

        try {
            return JSON.parse(rawBody) as MitreMappingResult;
        } catch {
            throw new MitreMappingServiceError('The backend returned invalid JSON for MITRE mappings.', response.status);
        }
    };
}

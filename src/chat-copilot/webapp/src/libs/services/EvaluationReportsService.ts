// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { EvaluationReportListResponse, UnifiedEvaluationReport } from '../models/EvaluationReports';
import { BackendServiceUrl, BaseService } from './BaseService';

export class EvaluationReportsServiceError extends Error {
    public readonly statusCode: number | null;

    constructor(message: string, statusCode: number | null = null) {
        super(message);
        this.name = 'EvaluationReportsServiceError';
        this.statusCode = statusCode;
    }
}

export class EvaluationReportsService extends BaseService {
    constructor(serviceUrl: string = BackendServiceUrl) {
        super(serviceUrl);
    }

    public readonly listReports = async (
        page = 1,
        pageSize = 20,
        accessToken?: string,
    ): Promise<EvaluationReportListResponse> => {
        const headers = new Headers(
            accessToken ? { Authorization: `Bearer ${accessToken}` } : undefined,
        );
        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        let response: Response;
        try {
            response = await fetch(
                new URL(`${baseUrl}evaluations/reports?page=${page}&pageSize=${pageSize}`),
                {
                    credentials: 'include',
                    method: 'GET',
                    headers,
                },
            );
        } catch {
            throw new EvaluationReportsServiceError('Unable to reach backend to list evaluation reports.');
        }

        if (!response.ok) {
            throw new EvaluationReportsServiceError(
                `Failed to list evaluation reports (HTTP ${response.status}).`,
                response.status,
            );
        }

        return (await response.json()) as EvaluationReportListResponse;
    };

    public readonly getReport = async (
        reportId: string,
        accessToken?: string,
    ): Promise<UnifiedEvaluationReport> => {
        const headers = new Headers(
            accessToken ? { Authorization: `Bearer ${accessToken}` } : undefined,
        );
        const baseUrl = this.serviceUrl.endsWith('/') ? this.serviceUrl : `${this.serviceUrl}/`;
        let response: Response;
        try {
            response = await fetch(
                new URL(`${baseUrl}evaluations/reports/${encodeURIComponent(reportId)}`),
                {
                    credentials: 'include',
                    method: 'GET',
                    headers,
                },
            );
        } catch {
            throw new EvaluationReportsServiceError('Unable to reach backend to load evaluation report.');
        }

        if (!response.ok) {
            throw new EvaluationReportsServiceError(
                `Failed to load report '${reportId}' (HTTP ${response.status}).`,
                response.status,
            );
        }

        return (await response.json()) as UnifiedEvaluationReport;
    };
}

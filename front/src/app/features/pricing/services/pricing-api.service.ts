import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CalculatePriceRequest,
  CalculatePriceResponse,
  PricingWorkspace,
} from '../models/pricing.models';

@Injectable({ providedIn: 'root' })
export class PricingApiService {
  private readonly baseUrl = 'http://localhost:5058/api/pricing';

  constructor(private readonly http: HttpClient) {}

  getWorkspace(productId: string, companyId?: string): Observable<PricingWorkspace> {
    const options = companyId ? { params: { companyId } } : {};
    return this.http.get<PricingWorkspace>(this.baseUrl + '/products/' + encodeURIComponent(productId) + '/workspace', options);
  }

  setStatus(companyId: string, id: string, status: number, reviewer: string, reason: string) {
    const path = '/companies/' + companyId + '/formations/' + encodeURIComponent(id) + '/status';
    return this.http.post(this.baseUrl + path, { status, reviewer, reason });
  }

  createSetting(companyId: string, kind: 'channels' | 'policies', value: unknown) {
    return this.http.post(this.baseUrl + '/companies/' + companyId + '/' + kind, value);
  }

  getReport<T>(companyId: string, kind: 'table' | 'history') {
    return this.http.get<T>(this.baseUrl + '/companies/' + companyId + '/' + kind);
  }

  simulate(request: CalculatePriceRequest): Observable<CalculatePriceResponse> {
    return this.http.post<CalculatePriceResponse>(`${this.baseUrl}/simulate`, request);
  }
}

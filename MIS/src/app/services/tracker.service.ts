import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type YesNo = 'Yes' | 'No';
export type YesNoNone = YesNo | 'None';

export interface TrackerItem {
  id: string;
  tn: string;
  username: string;
  productService: string;
  jobsheet: YesNo;
  jobsheetApproved: YesNoNone;
  prRaised: YesNoNone;
  prFormNumber: string;
  prApproved: YesNoNone;
  prNumber: string;
  comment: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  completedAtUtc: string | null;
}

export interface CreateTrackerItem {
  tn: string;
  username: string;
  productService: string;
  jobsheet: YesNo;
}

export interface UpdateTrackerItem extends CreateTrackerItem {
  expectedUpdatedAtUtc: string;
  jobsheetApproved: YesNoNone;
  prRaised: YesNoNone;
  prFormNumber: string;
  prApproved: YesNoNone;
  prNumber: string;
  comment: string;
}

const apiBaseUrl = (): string => {
  if (typeof window === 'undefined') return 'http://localhost:5001/api';
  const { protocol, hostname, port } = window.location;
  return port === '4200'
    ? `http://${hostname}:5001/api`
    : `${protocol}//${hostname}${port ? `:${port}` : ''}/api`;
};

@Injectable({ providedIn: 'root' })
export class TrackerService {
  private readonly http = inject(HttpClient);
  private readonly url = `${apiBaseUrl()}/tracker`;

  list(): Observable<TrackerItem[]> {
    return this.http.get<TrackerItem[]>(this.url);
  }

  create(item: CreateTrackerItem): Observable<TrackerItem> {
    return this.http.post<TrackerItem>(this.url, item);
  }

  update(id: string, item: UpdateTrackerItem): Observable<TrackerItem> {
    return this.http.put<TrackerItem>(`${this.url}/${encodeURIComponent(id)}`, item);
  }

  setCompleted(id: string, completed: boolean): Observable<TrackerItem> {
    const action = completed ? 'complete' : 'reopen';
    return this.http.post<TrackerItem>(`${this.url}/${encodeURIComponent(id)}/${action}`, {});
  }

  deleteCompleted(id: string): Observable<void> {
    return this.http.delete<void>(`${this.url}/${encodeURIComponent(id)}`);
  }
}

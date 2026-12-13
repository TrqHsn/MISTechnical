import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface User {
  [key: string]: any;
  samAccountName?: string;
  displayName?: string;
  userPrincipalName?: string;
  email?: string;
  managerEmail?: string;
  telephoneNumber?: string;
  enabled?: boolean;
}

export interface Computer {
  [key: string]: any;
}

export interface UnassignedComputer {
  objectGuid: string;
  name: string;
  destination: 'SDL' | 'DBO' | null;
  destinationPath: string | null;
  destinationDistinguishedName: string | null;
}

export interface ComputerMoveResult {
  name: string;
  destination: 'SDL' | 'DBO';
  destinationPath: string;
  destinationDistinguishedName: string;
  message: string;
}

export interface SmbItem {
  name: string;
  fullPath: string;
  isDirectory: boolean;
  size: number | null;
  lastModified: string;
  extension: string;
  isHidden: boolean;
  isSystem: boolean;
  type: string;
}

export interface SmbBrowseResponse {
  path: string;
  items: SmbItem[];
}

export interface LocalAdminPasswordSettings {
  sourceZipUrl: string;
  destinationBaseUrl: string;
}

export interface LocalAdminPasswordStatus {
  datasetStatus: 'LATEST' | 'CACHED' | 'UNAVAILABLE' | string;
  lastSuccessfulDownloadUtc: string | null;
  lastAttemptedDownloadUtc: string | null;
  nextScheduledDownloadUtc: string | null;
  totalRecords: number;
  refreshInProgress: boolean;
  processingStatus: string | null;
  lastError: string | null;
  sourceZipUrl: string;
  destinationBaseUrl: string;
}

export interface LocalAdminPasswordSearchRecord {
  identifier: string;
  searchValue: string;
  openUrl: string;
}

export interface LocalAdminPasswordSearchResponse {
  records: LocalAdminPasswordSearchRecord[];
  totalMatches: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

// Dynamically determine API base URL from current hostname
const getApiBaseUrl = (): string => {
  if (typeof window !== 'undefined') {
    const { protocol, hostname, port } = window.location;
    // When running from ng serve on port 4200, the backend lives on port 5001.
    if (port === '4200') {
      return `http://${hostname}:5001/api`;
    }
    // Otherwise use same origin for built/served app.
    return `${protocol}//${hostname}${port ? `:${port}` : ''}/api`;
  }
  return 'http://localhost:5001/api';
};

@Injectable({
  providedIn: 'root',
})
export class ApiService {
  private apiUrl = getApiBaseUrl();

  constructor(private http: HttpClient) { }

  // Users API calls
  searchUsers(searchTerm: string): Observable<User[]> {
    return this.http.get<User[]>(`${this.apiUrl}/users/search?searchTerm=${encodeURIComponent(searchTerm)}`);
  }

  getUserBySamAccountName(samAccountName: string): Observable<User> {
    return this.http.get<User>(`${this.apiUrl}/users/${encodeURIComponent(samAccountName)}`);
  }

  // Computers API calls
  searchComputers(searchTerm: string): Observable<Computer[]> {
    return this.http.get<Computer[]>(`${this.apiUrl}/computers/search?searchTerm=${encodeURIComponent(searchTerm)}`);
  }

  getComputerByName(computerName: string): Observable<Computer> {
    return this.http.get<Computer>(`${this.apiUrl}/computers/${encodeURIComponent(computerName)}`);
  }

  getUnassignedComputers(): Observable<UnassignedComputer[]> {
    return this.http.get<UnassignedComputer[]>(`${this.apiUrl}/computers/unassigned`);
  }

  moveUnassignedComputer(objectGuid: string): Observable<ComputerMoveResult> {
    return this.http.post<ComputerMoveResult>(
      `${this.apiUrl}/computers/unassigned/${encodeURIComponent(objectGuid)}/move`,
      {}
    );
  }

  updateComputerDescription(computerName: string, description: string): Observable<any> {
    return this.http.put(`${this.apiUrl}/computers/${encodeURIComponent(computerName)}/description`, JSON.stringify(description), {
      headers: { 'Content-Type': 'application/json' }
    });
  }

  sendAlertMessage(payload: { computerName?: string; userPrincipalName?: string; message: string }): Observable<any> {
    return this.http.post(`${this.apiUrl}/alerts/send`, payload);
  }

  // Devices API calls
  getLastDevices(): Observable<{ [key: string]: number }> {
    return this.http.get<{ [key: string]: number }>(`${this.apiUrl}/devices/last`);
  }

  // Unlock all locked AD user accounts
  unlockAllUsers(): Observable<{ unlocked: string[]; failed: { samAccountName: string; reason: string }[] }> {
    return this.http.post<{ unlocked: string[]; failed: { samAccountName: string; reason: string }[] }>(`${this.apiUrl}/users/unlock-all`, null);
  }

  // Update user attributes by userPrincipalName (UPN)
  updateUserAttributes(userPrincipalName: string, payload: { department?: string; title?: string; manager?: string; telephoneNumber?: string }): Observable<any> {
    return this.http.put(`${this.apiUrl}/users/${encodeURIComponent(userPrincipalName)}/attributes`, payload);
  }

  browseSmb(path: string): Observable<SmbBrowseResponse> {
    return this.http.get<SmbBrowseResponse>(`${this.apiUrl}/smb/browse?path=${encodeURIComponent(path)}`);
  }

  getSmbFileDownloadUrl(path: string): string {
    return `${this.apiUrl}/smb/download/file?path=${encodeURIComponent(path)}`;
  }

  getSmbFolderDownloadUrl(path: string): string {
    return `${this.apiUrl}/smb/download/folder?path=${encodeURIComponent(path)}`;
  }

  generateEmail(formData: any): Observable<Blob> {
    return this.http.post(`${this.apiUrl}/email/generate`, formData, { responseType: 'blob' });
  }

  generateMailStorageNotification(payload: {
    samAccountName: string;
    category: 'Archive Mail' | 'Mailbox';
    htmlBody: string;
    includeManagerInCc: boolean;
  }): Observable<Blob> {
    return this.http.post(`${this.apiUrl}/mail-storage-notification/generate`, payload, {
      responseType: 'blob'
    });
  }

  getLocalAdminPasswordSettings(): Observable<LocalAdminPasswordSettings> {
    return this.http.get<LocalAdminPasswordSettings>(`${this.apiUrl}/local-admin-password/settings`);
  }

  saveLocalAdminPasswordSettings(
    settings: LocalAdminPasswordSettings
  ): Observable<LocalAdminPasswordSettings> {
    return this.http.put<LocalAdminPasswordSettings>(
      `${this.apiUrl}/local-admin-password/settings`,
      settings
    );
  }

  getLocalAdminPasswordStatus(): Observable<LocalAdminPasswordStatus> {
    return this.http.get<LocalAdminPasswordStatus>(`${this.apiUrl}/local-admin-password/status`);
  }

  searchLocalAdminPasswordRecords(
    query: string,
    page: number,
    pageSize: number
  ): Observable<LocalAdminPasswordSearchResponse> {
    const params = `q=${encodeURIComponent(query)}&page=${page}&pageSize=${pageSize}`;
    return this.http.get<LocalAdminPasswordSearchResponse>(
      `${this.apiUrl}/local-admin-password/search?${params}`
    );
  }

  refreshLocalAdminPasswordDataset(): Observable<LocalAdminPasswordStatus> {
    return this.http.post<LocalAdminPasswordStatus>(
      `${this.apiUrl}/local-admin-password/refresh`,
      {}
    );
  }
}

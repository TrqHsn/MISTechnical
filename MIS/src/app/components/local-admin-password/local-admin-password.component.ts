import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, HostListener, OnDestroy, OnInit, computed, signal } from '@angular/core';
import { Subject, catchError, debounceTime, interval, of, switchMap, takeUntil } from 'rxjs';
import { ApiService, LocalAdminPasswordSearchResponse, LocalAdminPasswordStatus } from '../../services/api';
import { AuthService } from '../../services/auth.service';

@Component({
  selector: 'app-local-admin-password',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './local-admin-password.component.html',
  styleUrl: './local-admin-password.component.css'
})
export class LocalAdminPasswordComponent implements OnInit, OnDestroy {
  readonly sourceZipUrl = signal('');
  readonly destinationBaseUrl = signal('');
  readonly status = signal<LocalAdminPasswordStatus | null>(null);
  readonly configurationModalOpen = signal(false);
  readonly searchText = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(25);
  readonly results = signal<LocalAdminPasswordSearchResponse | null>(null);
  readonly settingsLoading = signal(true);
  readonly statusError = signal('');
  readonly settingsError = signal('');
  readonly settingsSaved = signal(false);
  readonly savingSettings = signal(false);
  readonly refreshRequestPending = signal(false);
  readonly refreshError = signal('');
  readonly searchLoading = signal(false);
  readonly searchError = signal('');
  readonly canManage = computed(() => {
    const user = this.authService.user();
    return !!user && (
      user.roles.includes('Admin')
      || user.permissions['LocalAdminPassword']?.toLowerCase() === 'full'
    );
  });
  readonly totalPages = computed(() => Math.max(this.results()?.totalPages ?? 0, 1));
  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    const start = Math.max(1, Math.min(this.page() - 2, total - 4));
    const end = Math.min(total, start + 4);
    return Array.from({ length: end - start + 1 }, (_, index) => start + index);
  });
  readonly refreshing = computed(() =>
    this.refreshRequestPending() || this.status()?.refreshInProgress === true
  );

  private readonly searchRequests = new Subject<{ query: string; page: number; pageSize: number } | null>();
  private readonly destroy$ = new Subject<void>();

  constructor(
    private readonly apiService: ApiService,
    private readonly authService: AuthService
  ) {
    this.searchRequests.pipe(
      debounceTime(250),
      switchMap(request => request
        ? this.apiService.searchLocalAdminPasswordRecords(
          request.query,
          request.page,
          request.pageSize
        ).pipe(
          catchError(error => {
            this.searchError.set(this.getErrorMessage(error, 'Unable to search the cached dataset.'));
            return of(null);
          })
        )
        : of(null)),
      takeUntil(this.destroy$)
    ).subscribe(response => {
      this.results.set(response);
      this.searchLoading.set(false);
    });
  }

  ngOnInit(): void {
    this.loadSettings();
    this.loadStatus();
    interval(10_000).pipe(
      takeUntil(this.destroy$)
    ).subscribe(() => this.loadStatus());
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  onSearchInput(value: string): void {
    this.searchText.set(value);
    this.page.set(1);
    this.searchError.set('');
    this.results.set(null);
    const query = value.trim();
    if (!query) {
      this.searchLoading.set(false);
      this.searchRequests.next(null);
      return;
    }
    this.searchLoading.set(true);
    this.searchRequests.next({ query, page: 1, pageSize: this.pageSize() });
  }

  changePageSize(value: string): void {
    const nextPageSize = Number(value);
    if (nextPageSize !== 25 && nextPageSize !== 50 && nextPageSize !== 100) {
      return;
    }
    this.pageSize.set(nextPageSize);
    this.page.set(1);
    this.searchCurrentPage();
  }

  changePage(nextPage: number): void {
    if (nextPage < 1 || nextPage > this.totalPages() || nextPage === this.page()) {
      return;
    }
    this.page.set(nextPage);
    this.searchCurrentPage();
  }

  clearSearch(): void {
    this.searchText.set('');
    this.page.set(1);
    this.results.set(null);
    this.searchError.set('');
    this.searchLoading.set(false);
    this.searchRequests.next(null);
  }

  openLinkConfiguration(): void {
    this.settingsError.set('');
    this.settingsSaved.set(false);
    this.configurationModalOpen.set(true);
  }

  closeLinkConfiguration(): void {
    this.configurationModalOpen.set(false);
  }

  @HostListener('document:keydown.escape')
  closeLinkConfigurationOnEscape(): void {
    if (this.configurationModalOpen())
      this.closeLinkConfiguration();
  }

  saveSettings(): void {
    const sourceZipUrl = this.sourceZipUrl().trim();
    const destinationBaseUrl = this.destinationBaseUrl().trim();
    if (!this.isHttpUrl(sourceZipUrl, true, false)) {
      this.settingsError.set('Enter a valid HTTP or HTTPS source ZIP URL.');
      return;
    }
    if (!this.isHttpUrl(destinationBaseUrl, true, true)) {
      this.settingsError.set('Enter a valid HTTP or HTTPS destination base URL.');
      return;
    }

    this.savingSettings.set(true);
    this.settingsError.set('');
    this.settingsSaved.set(false);
    this.apiService.saveLocalAdminPasswordSettings({ sourceZipUrl, destinationBaseUrl }).pipe(
      takeUntil(this.destroy$)
    ).subscribe({
      next: saved => {
        this.sourceZipUrl.set(saved.sourceZipUrl);
        this.destinationBaseUrl.set(saved.destinationBaseUrl);
        this.status.update(current => current
          ? { ...current, sourceZipUrl: saved.sourceZipUrl, destinationBaseUrl: saved.destinationBaseUrl }
          : current);
        this.settingsSaved.set(true);
        this.savingSettings.set(false);
      },
      error: error => {
        this.settingsError.set(this.getErrorMessage(error, 'Unable to save the configuration.'));
        this.savingSettings.set(false);
      }
    });
  }

  refreshDataset(): void {
    this.refreshRequestPending.set(true);
    this.refreshError.set('');
    this.apiService.refreshLocalAdminPasswordDataset().pipe(
      takeUntil(this.destroy$)
    ).subscribe({
      next: status => {
        this.status.set(status);
        this.refreshRequestPending.set(false);
        this.page.set(1);
        this.searchCurrentPage();
      },
      error: error => {
        this.refreshError.set(this.getErrorMessage(error, 'The dataset refresh failed.'));
        this.refreshRequestPending.set(false);
        this.loadStatus();
      }
    });
  }

  private searchCurrentPage(): void {
    const query = this.searchText().trim();
    if (!query) {
      this.results.set(null);
      this.searchLoading.set(false);
      return;
    }
    this.searchLoading.set(true);
    this.searchError.set('');
    this.searchRequests.next({
      query,
      page: this.page(),
      pageSize: this.pageSize()
    });
  }

  private loadSettings(): void {
    this.apiService.getLocalAdminPasswordSettings().pipe(
      takeUntil(this.destroy$)
    ).subscribe({
      next: settings => {
        this.sourceZipUrl.set(settings.sourceZipUrl);
        this.destinationBaseUrl.set(settings.destinationBaseUrl);
        this.settingsLoading.set(false);
      },
      error: error => {
        this.settingsError.set(this.getErrorMessage(error, 'Unable to load the configuration.'));
        this.settingsLoading.set(false);
      }
    });
  }

  private loadStatus(): void {
    this.apiService.getLocalAdminPasswordStatus().pipe(
      takeUntil(this.destroy$)
    ).subscribe({
      next: status => {
        this.status.set(status);
        this.statusError.set('');
      },
      error: error => {
        this.statusError.set(this.getErrorMessage(error, 'Unable to load dataset status.'));
      }
    });
  }

  private isHttpUrl(value: string, allowQuery: boolean, allowFragment: boolean): boolean {
    try {
      const url = new URL(value);
      return ['http:', 'https:'].includes(url.protocol)
        && !!url.hostname
        && !url.username
        && !url.password
        && (allowQuery || !url.search)
        && (allowFragment || !url.hash);
    } catch {
      return false;
    }
  }

  private getErrorMessage(error: unknown, fallback: string): string {
    if (error instanceof HttpErrorResponse) {
      const response = error.error as { message?: string; lastError?: string } | null;
      return response?.message || response?.lastError || error.message || fallback;
    }
    return error instanceof Error ? error.message : fallback;
  }
}

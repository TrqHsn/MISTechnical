import { DatePipe } from '@angular/common';
import { Component, computed, Inject, OnInit, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import {
  CreateTrackerItem,
  TrackerItem,
  TrackerService,
  UpdateTrackerItem,
  YesNo,
  YesNoNone
} from '../../services/tracker.service';

interface TrackerDraft {
  id: string;
  expectedUpdatedAtUtc: string;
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
}

@Component({
  selector: 'app-tracker',
  standalone: true,
  imports: [DatePipe, FormsModule],
  templateUrl: './tracker.component.html',
  styleUrl: './tracker.component.css'
})
export class TrackerComponent implements OnInit {
  readonly records = signal<TrackerItem[]>([]);
  readonly query = signal('');
  readonly editor = signal<TrackerDraft | null>(null);
  readonly completedExpanded = signal(false);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly message = signal('');
  readonly activeItems = computed(() => this.filteredItems(false));
  readonly completedItems = computed(() => this.filteredItems(true));
  readonly dashboard = computed(() => {
    const active = this.records().filter(item => item.completedAtUtc === null);
    return {
      jobsheetOutstanding: active.filter(item => item.jobsheet === 'No' || String(item.jobsheet) === 'None').length,
      prOutstanding: active.filter(item => item.prRaised === 'No' || item.prRaised === 'None').length,
      jobsheetApproved: active.filter(item => item.jobsheetApproved === 'Yes').length
    };
  });

  constructor(
    @Inject(TrackerService)
    private readonly tracker: Pick<TrackerService, 'list' | 'create' | 'update' | 'setCompleted' | 'deleteCompleted'>
  ) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.tracker.list().subscribe({
      next: items => {
        this.records.set(items);
        this.loading.set(false);
      },
      error: () => {
        this.message.set('Tracker records could not be loaded. Please try again.');
        this.loading.set(false);
      }
    });
  }

  openCreate(): void {
    this.message.set('');
    this.editor.set(this.newDraft());
  }

  edit(item: TrackerItem): void {
    this.message.set('');
    this.editor.set({
      id: item.id,
      expectedUpdatedAtUtc: item.updatedAtUtc,
      tn: item.tn,
      username: item.username,
      productService: item.productService,
      jobsheet: item.jobsheet,
      jobsheetApproved: item.jobsheetApproved,
      prRaised: item.prRaised,
      prFormNumber: item.prFormNumber,
      prApproved: item.prApproved,
      prNumber: item.prNumber,
      comment: item.comment
    });
  }

  closeEditor(): void {
    this.editor.set(null);
  }

  toggleCompleted(): void {
    this.completedExpanded.update(expanded => !expanded);
  }

  setPrRaised(value: YesNoNone): void {
    const draft = this.editor();
    if (!draft) return;
    draft.prRaised = value;
    if (value !== 'Yes') draft.prFormNumber = '';
  }

  setPrApproved(value: YesNoNone): void {
    const draft = this.editor();
    if (!draft) return;
    draft.prApproved = value;
    if (value !== 'Yes') draft.prNumber = '';
  }

  save(): void {
    const draft = this.editor();
    if (!draft) return;
    if (!draft.tn.trim() || !draft.username.trim() || !draft.productService.trim()) {
      this.message.set('TN, username, and product/service are required.');
      return;
    }

    this.saving.set(true);
    this.message.set('');
    if (!draft.id) {
      const request: CreateTrackerItem = {
        tn: draft.tn.trim(),
        username: draft.username.trim(),
        productService: draft.productService.trim(),
        jobsheet: draft.jobsheet
      };
      this.tracker.create(request).subscribe({
        next: item => this.finishSave(item),
        error: () => this.failSave('Tracker record could not be created.')
      });
      return;
    }

    const request: UpdateTrackerItem = {
      expectedUpdatedAtUtc: draft.expectedUpdatedAtUtc,
      tn: draft.tn.trim(),
      username: draft.username.trim(),
      productService: draft.productService.trim(),
      jobsheet: draft.jobsheet,
      jobsheetApproved: draft.jobsheetApproved,
      prRaised: draft.prRaised,
      prFormNumber: draft.prRaised === 'Yes' ? draft.prFormNumber.trim() : '',
      prApproved: draft.prApproved,
      prNumber: draft.prApproved === 'Yes' ? draft.prNumber.trim() : '',
      comment: draft.comment.trim()
    };
    this.tracker.update(draft.id, request).subscribe({
      next: item => this.finishSave(item),
      error: (error: unknown) => {
        if (error instanceof HttpErrorResponse && error.status === 409) {
          this.failSave('This record changed elsewhere. Close and reopen it before saving again.');
          this.load();
          return;
        }
        this.failSave('Tracker record could not be updated.');
      }
    });
  }

  setCompleted(item: TrackerItem, completed: boolean): void {
    this.saving.set(true);
    this.message.set('');
    this.tracker.setCompleted(item.id, completed).subscribe({
      next: updated => {
        this.replaceRecord(updated);
        this.saving.set(false);
      },
      error: () => {
        this.message.set('Tracker record status could not be updated.');
        this.saving.set(false);
      }
    });
  }

  deleteCompleted(item: TrackerItem): void {
    if (typeof window === 'undefined'
      || !window.confirm(`Permanently delete completed tracker ${item.tn}?`)) {
      return;
    }

    this.saving.set(true);
    this.message.set('');
    this.tracker.deleteCompleted(item.id).subscribe({
      next: () => {
        this.records.update(records => records.filter(record => record.id !== item.id));
        this.saving.set(false);
      },
      error: () => {
        this.message.set('Completed tracker record could not be deleted.');
        this.saving.set(false);
      }
    });
  }

  private finishSave(item: TrackerItem): void {
    this.replaceRecord(item);
    this.editor.set(null);
    this.saving.set(false);
  }

  private failSave(error: string): void {
    this.message.set(error);
    this.saving.set(false);
  }

  private replaceRecord(updated: TrackerItem): void {
    this.records.update(records => {
      const exists = records.some(item => item.id === updated.id);
      return exists
        ? records.map(item => item.id === updated.id ? updated : item)
        : [updated, ...records];
    });
  }

  private filteredItems(completed: boolean): TrackerItem[] {
    const normalizedQuery = this.query().trim().toLowerCase();
    return this.records()
      .filter(item => (item.completedAtUtc !== null) === completed)
      .filter(item => !normalizedQuery
        || item.tn.toLowerCase().includes(normalizedQuery)
        || item.username.toLowerCase().includes(normalizedQuery))
      .sort((a, b) => Date.parse(b.updatedAtUtc) - Date.parse(a.updatedAtUtc));
  }

  private newDraft(): TrackerDraft {
    return {
      id: '',
      expectedUpdatedAtUtc: '',
      tn: '',
      username: '',
      productService: '',
      jobsheet: 'Yes',
      jobsheetApproved: 'None',
      prRaised: 'None',
      prFormNumber: '',
      prApproved: 'None',
      prNumber: '',
      comment: ''
    };
  }
}

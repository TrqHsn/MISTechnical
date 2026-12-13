import { EMPTY, of } from 'rxjs';
import { TrackerComponent } from './tracker.component';
import { TrackerItem, TrackerService } from '../../services/tracker.service';

describe('TrackerComponent', () => {
  const createComponent = (): TrackerComponent =>
    new TrackerComponent({
      list: () => of([]),
      create: () => EMPTY,
      update: () => EMPTY,
      setCompleted: () => EMPTY,
      deleteCompleted: () => EMPTY
    });

  it('counts only active items in the dashboard', () => {
    const component = createComponent();
    const records: TrackerItem[] = [
      {
        id: 'active-1',
        tn: 'TN-1',
        username: 'alice',
        productService: 'Laptop',
        jobsheet: 'No',
        jobsheetApproved: 'Yes',
        prRaised: 'None',
        prFormNumber: '',
        prApproved: 'None',
        prNumber: '',
        comment: '',
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-01T00:00:00Z',
        completedAtUtc: null
      },
      {
        id: 'complete-1',
        tn: 'TN-2',
        username: 'bob',
        productService: 'Dock',
        jobsheet: 'No',
        jobsheetApproved: 'Yes',
        prRaised: 'No',
        prFormNumber: '',
        prApproved: 'No',
        prNumber: '',
        comment: '',
        createdAtUtc: '2026-01-01T00:00:00Z',
        updatedAtUtc: '2026-01-02T00:00:00Z',
        completedAtUtc: '2026-01-02T00:00:00Z'
      }
    ];

    component.records.set(records);

    expect(component.dashboard()).toEqual({
      jobsheetOutstanding: 1,
      prOutstanding: 1,
      jobsheetApproved: 1
    });
  });

  it('clears conditional values when their controlling choice is not Yes', () => {
    const component = createComponent();
    component.openCreate();
    const draft = component.editor()!;
    draft.prFormNumber = 'FORM-12';
    draft.prNumber = 'PR-12';

    component.setPrRaised('No');
    component.setPrApproved('None');

    expect(draft.prFormNumber).toBe('');
    expect(draft.prNumber).toBe('');
  });

  it('starts a new tracker with the requested default choices', () => {
    const component = createComponent();
    component.openCreate();
    const draft = component.editor()!;

    expect(draft.jobsheet).toBe('Yes');
    expect(draft.jobsheetApproved).toBe('None');
    expect(draft.prRaised).toBe('None');
    expect(draft.prApproved).toBe('None');
  });

  it('keeps completed records collapsed initially', () => {
    expect(createComponent().completedExpanded()).toBe(false);
  });
});

import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { Component, DestroyRef, Injectable, Input, inject, provideAppInitializer, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { ActivatedRoute, CanActivateFn, Router, RouterLink, RouterLinkActive, RouterOutlet, provideRouter } from '@angular/router';
import { DatePipe } from '@angular/common';
import { AbstractControl, FormBuilder, FormControl, FormRecord, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api, safeErrors } from './api';
import { Assignment, CaseDetail, Message, Opening, Queue } from './models';

@Injectable()
class Page {
  readonly api = inject(Api);
  readonly router = inject(Router);
  readonly route = inject(ActivatedRoute);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly notice = signal('');

  async run(task: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try { await task(); }
    catch (error) { this.error.set((error as Error).message || 'The action could not be completed.'); }
    finally { this.busy.set(false); }
  }
}

@Component({selector: 'page-status', template: `
  @if (page.error()) { <p class="alert error" role="alert">{{page.error()}}</p> }
  @if (page.notice()) { <p class="alert" role="status">{{page.notice()}}</p> }
  @if (page.busy()) { <p class="muted" role="status">Working…</p> }
`})
class PageStatus { page = inject(Page); }

@Component({selector: 'portal-root', imports: [RouterOutlet, RouterLink, RouterLinkActive, PageStatus], providers: [Page], template: `
<header class="masthead"><div class="bar">
  <a class="brand" routerLink="/openings"><span class="brand-mark">IP</span> Internship Portal</a>
  <nav aria-label="Main navigation">
    <a routerLink="/openings" routerLinkActive="active">Openings</a>
    @if (user(); as person) {
      <a routerLink="/queue" routerLinkActive="active">{{person.role === 'Applicant' ? 'My applications' : 'Work queue'}}</a>
      <a routerLink="/inbox" routerLinkActive="active">Inbox</a>
      @if (person.role === 'HR' || person.role === 'HiringManager') { <a routerLink="/manage" routerLinkActive="active">Manage openings</a> }
      <button class="quiet" (click)="logout()" [disabled]="page.busy()">Sign out</button>
    } @else { <a routerLink="/login" routerLinkActive="active">Sign in</a> }
  </nav>
  <button class="theme-toggle secondary" type="button" [attr.aria-pressed]="dark()" (click)="toggleTheme()">
    <span class="theme-icon" aria-hidden="true">{{dark() ? "☀" : "☾"}}</span>
    {{dark() ? "Light mode" : "Dark mode"}}
  </button>
</div></header>
<main><page-status/><router-outlet/></main>
`})
class App {
  page = inject(Page);
  user = this.page.api.user;
  dark = signal(document.documentElement.dataset["theme"] === "dark");

  toggleTheme() {
    this.dark.update(dark => !dark);
    const theme = this.dark() ? "dark" : "light";
    document.documentElement.dataset["theme"] = theme;
    try { localStorage.setItem("portal-theme", theme); } catch { /* The current page still uses the chosen theme. */ }
  }

  logout() { return this.page.run(async () => { await this.page.api.logout(); await this.page.router.navigateByUrl('/openings'); }); }
}

@Component({imports: [ReactiveFormsModule, PageStatus], providers: [Page], template: `
<section class="narrow">
  <h1>{{register() ? 'Create an applicant account' : 'Sign in'}}</h1>
  <page-status/>
  <form [formGroup]="form" (ngSubmit)="submit()" class="card stack">
    <label>Email address <input type="email" formControlName="email" autocomplete="username"></label>
    @if (form.controls.email.touched && form.controls.email.invalid) { <small class="validation">Enter a valid email address.</small> }
    <label>Password <input type="password" formControlName="password" [attr.autocomplete]="register() ? 'new-password' : 'current-password'"></label>
    @if (register()) { <small>Use at least 6 characters with uppercase, lowercase, a number and a symbol.</small> }
    <button [disabled]="form.invalid || page.busy()">{{register() ? 'Create account' : 'Sign in'}}</button>
  </form>
  <button class="link" (click)="register.set(!register())">{{register() ? 'Use an existing account' : 'Register as an applicant'}}</button>
</section>`})
class Login {
  page = inject(Page);
  register = signal(false);
  form = inject(FormBuilder).nonNullable.group({
    email: ['', (control: AbstractControl<string>) => {
      const email = control.value.trim();
      if (!email) return {required: true};
      return Validators.email(new FormControl(email, {nonNullable: true}));
    }],
    password: ['', Validators.required]
  });
  submit() { return this.page.run(async () => {
    const {email, password} = this.form.getRawValue();
    await this.page.api.login(email.trim(), password, this.register());
    await this.page.router.navigateByUrl(this.page.api.user()?.role === 'Applicant' ? '/openings' : '/queue');
  }); }
}

@Component({imports: [RouterLink, DatePipe, PageStatus], providers: [Page], template: `
<section class="heading"><h1>Internship openings</h1><p>Find a role and review its requirements before you apply.</p></section>
<page-status/>
<div class="grid">
  @for (opening of openings(); track opening.id) {
    <article class="card opening">
      <span class="tag">{{opening.requiresAssessment ? 'Interview or assessment' : 'Application review'}}</span>
      <h2>{{opening.title}}</h2><p class="opening-description">{{opening.description}}</p>
      <footer class="opening-footer">
        <small>Deadline {{opening.deadline | date:'medium':'+0500'}} PKT</small>
        <a class="button" [routerLink]="['/openings', opening.id]">View requirements</a>
      </footer>
    </article>
  } @empty { @if (!page.busy()) { <p class="muted">There are no published openings yet.</p> } }
</div>`})
class Openings {
  page = inject(Page);
  openings = signal<Opening[]>([]);
  ngOnInit() { return this.page.run(async () => this.openings.set(await this.page.api.openings())); }
}

@Component({selector: 'application-form', imports: [ReactiveFormsModule], template: `
<form class="stack" [formGroup]="form" (ngSubmit)="submit()">
  <div class="fields">
    <label>Full name <input formControlName="name"></label>
    <label>Phone <input type="tel" formControlName="phone"></label>
    <label>Degree program <input formControlName="degree"></label>
    <label>Semester <input type="number" min="1" max="16" formControlName="semester"></label>
  </div>
  @if (form.touched && form.invalid) { <small class="validation">Complete the required fields and enter a semester from 1 to 16.</small> }
  <label>Skills and relevant experience <textarea formControlName="skills" maxlength="2000"></textarea></label>
  <fieldset><legend>Supporting documents</legend>
    <p class="muted">PDF, up to 5 MiB each. HR may request missing or unreadable documents if the opening allows clarification.</p>
    @for (kind of kinds; track kind) {
      <label class="file-field">
        <span>{{kind}} · {{hasDocument(kind) ? "Ready" : "Missing"}}</span>
        <input type="file" [attr.aria-label]="kind" accept="application/pdf,.pdf" (change)="select(kind, $event)">
      </label>
    }
  </fieldset>
  <button [disabled]="form.invalid || page.busy()">{{detail ? 'Send corrections' : 'Submit application'}}</button>
</form>`})
class ApplicationForm {
  page = inject(Page);
  @Input({required: true}) opening!: Opening;
  @Input() detail?: CaseDetail;
  form = inject(FormBuilder).nonNullable.group({
    name: ['', Validators.required], phone: ['', Validators.required], degree: ['', Validators.required],
    semester: [1, [Validators.required, Validators.min(1), Validators.max(16)]], skills: ['']
  });
  private files = new Map<string, File>();
  private selectedDocuments = signal<string[]>([]);
  hasDocument(kind: string) {
    return this.selectedDocuments().includes(kind) || !!this.detail?.documents.some(doc => doc.kind === kind);
  }
  private submissionId = crypto.randomUUID();
  get kinds() { return this.opening.documents.split(',').map(part => part.trim()); }
  ngOnInit() { if (this.detail) this.form.patchValue(this.detail); }
  select(kind: string, event: Event) {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (file) this.files.set(kind, file); else this.files.delete(kind);
    this.selectedDocuments.set([...this.files.keys()]);
  }
  submit() { return this.page.run(async () => {
    const data = new FormData();
    Object.entries(this.form.getRawValue()).forEach(([key, value]) => data.set(key, String(value)));
    this.files.forEach((file, kind) => data.set(kind, file));
    if (this.detail) {
      data.set('version', this.detail.version);
      await this.page.api.correct(this.detail.id, data);
      await this.page.router.navigateByUrl('/queue');
    } else {
      data.set('openingId', String(this.opening.id));
      data.set('submissionId', this.submissionId);
      const result = await this.page.api.apply(data);
      await this.page.router.navigate(['/cases', result.id]);
    }
  }); }
}
 
@Component({imports: [DatePipe, RouterLink, PageStatus, ApplicationForm], providers: [Page], template: `
<page-status/>
@if (opening(); as item) {
  <a routerLink="/openings">← All openings</a>
  <div class="heading"><h1>{{item.title}}</h1><p>{{item.description}}</p></div>
  <div class="card stack">
    <h2>Requirements</h2>
    <p>{{item.degree}}, semester {{item.minimumSemester}} or above</p><p>{{item.skills}}</p>
    <p><strong>Documents</strong> {{item.documents}}</p>
    <p><strong>Screening criteria</strong> {{item.screeningCriteria}}</p>
    @if (item.requiresAssessment) { <p><strong>Assessment</strong> {{item.assessmentCriteria}}</p> }
    <p><strong>Deadline</strong> {{item.deadline | date:'medium':'+0500'}} PKT</p>
    <p class="muted">{{item.allowLate ? 'HR may process late submissions.' : 'Late submissions require HR policy review.'}}</p>
  </div>
  @if (page.api.user()?.role === 'Applicant') {
    <section class="card stack"><h2>Apply for this internship</h2><application-form [opening]="item"/></section>
  } @else if (!page.api.user()) { <a class="button" routerLink="/login">Sign in to apply</a> }
}
`})
class OpeningPage {
  page = inject(Page);
  opening = signal<Opening | null>(null);
  ngOnInit() { return this.page.run(async () => this.opening.set(await this.page.api.opening(Number(this.page.route.snapshot.paramMap.get('id'))))); }
}

const stages = ['Permission','Completeness','Correction','Eligibility','Screening','Shortlist','Scheduling','Assessment','Recommendation','Approval','Offer','Policy','PendingReview','Outcome','Close','Closed'];
function label(value: string) {
  return value.replace(/-/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').replace(/^./, letter => letter.toUpperCase());
}
@Component({imports: [DatePipe, RouterLink, ReactiveFormsModule, PageStatus], providers: [Page], template: `
<div class="heading"><h1>{{applicant ? 'My applications' : 'Work queue'}}</h1>
<p>{{applicant ? 'Track submissions, assessment dates and outcomes.' : label(page.api.user()?.role || '')}}</p></div>
<form class="toolbar queue-filters" [formGroup]="filter" (ngSubmit)="load(1)">
  <label>Stage <select formControlName="stage"><option value="">All stages</option>
    @for (stage of stages; track stage) { <option [value]="stage">{{label(stage)}}</option> }</select></label>
  <label>Opportunity <select formControlName="openingId"><option value="">All openings</option>
    @for (opening of openings(); track opening.id) { <option [value]="opening.id">{{opening.title}}</option> }</select></label>
  @if (!applicant) { <label class="check"><input type="checkbox" formControlName="overdue"> Due or overdue</label> }
  <div class="filter-actions">
    <button class="secondary" [disabled]="page.busy()">Refresh queue</button>
    <button type="button" class="secondary" (click)="filter.reset()">Clear filters</button>
  </div>
</form>
@if (filter.value.overdue) {
  <p class="muted">Showing only applications with a deadline or follow-up time that has passed.</p>
}
<page-status/>
@if (queue(); as result) {
  @if (result.summary) {
    <section class="card summary"><h2>Matching applications</h2>
      <div class="tags"><span class="tag">{{result.total}} total</span><span class="tag">{{result.overdueCount}} due or overdue</span>
      @for (row of result.summary; track row.stage) { <span class="tag">{{label(row.stage)}} · {{row.count}}</span> }
      @for (row of result.outcomes; track row.outcome) { <span class="tag">{{row.outcome}} · {{row.count}}</span> }</div>
    </section>
  }
  @if (metrics().length) {
    <details class="card"><summary>Recruitment measures and proposed targets</summary>
      <div class="table-wrap"><table><thead><tr><th>Measure</th><th>Observed</th><th>Target</th></tr></thead><tbody>
        @for (metric of metrics(); track metric.name) {
          <tr><td>{{metric.name}}</td><td>{{metric.total ? metric.met + " / " + metric.total : "—"}}</td><td>{{metric.target}}</td></tr>
        }
      </tbody></table></div>
    </details>
  }
  <div class="table-wrap"><table><thead><tr><th>Reference</th><th>Opening</th><th>Stage</th><th class="queue-date">Entered stage</th>@if (!applicant) { <th class="queue-date">Due (PKT)</th> }<th class="table-action">Actions</th></tr></thead><tbody>
    @for (row of result.items; track row.id) {
      <tr><td><a [routerLink]="['/cases', row.id]">#{{row.id}}</a></td><td>{{row.title}} <small>· {{row.requiresAssessment ? 'CT1' : 'CT2'}}</small></td>
      <td><span class="tag">{{label(row.stage)}}</span></td><td class="queue-date">{{row.stageAt | date:'medium':'+0500'}}</td>
      @if (!applicant) { <td class="queue-date">{{row.dueAt ? (row.dueAt | date:'medium':'+0500') : '—'}}</td> }
      <td class="table-action"><a class="button secondary compact" [routerLink]="['/cases', row.id]"
        [attr.aria-label]="'View details for application #' + row.id">View details</a></td></tr>
    } @empty { <tr><td [attr.colspan]="applicant ? 5 : 6">
      {{filter.value.overdue ? 'No due or overdue applications match. Uncheck the box to include cases that are on time.' : page.api.user()?.role === 'EvaluationPanel' && !filter.value.stage && !filter.value.openingId
        ? 'No assigned interviews are at Scheduling or Assessment. A shortlisted assessment case will appear here.'
        : 'No applications match these filters.'}}
    </td></tr> }
  </tbody></table></div>
  <div class="toolbar"><span>{{result.total}} records · Page {{result.page}}</span>
    <button class="secondary" [disabled]="page.busy() || result.page <= 1" (click)="load(result.page - 1)">Previous</button>
    <button class="secondary" [disabled]="page.busy() || result.page * result.pageSize >= result.total" (click)="load(result.page + 1)">Next</button>
  </div>
}`})
class QueuePage {
  page = inject(Page); label = label; stages = stages;
  get applicant() { return this.page.api.user()?.role === 'Applicant'; }
  queue = signal<Queue | null>(null);
  metrics = signal<{name: string; met: number; total: number; target: string}[]>([]);
  openings = signal<Opening[]>([]);
  filter = inject(FormBuilder).nonNullable.group({stage: '', openingId: '', overdue: false});
  private readonly destroyRef = inject(DestroyRef);
  private requestNumber = 0;

  ngOnInit() {
    this.filter.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.queue.set(null);
      void this.load(1);
    });
    void this.load(1);
    void this.page.api.openings().then(openings => {
      if (!this.destroyRef.destroyed) this.openings.set(openings);
    }).catch(() => {
      if (!this.destroyRef.destroyed) this.page.error.set('Could not load the opening options. Reload the page and try again.');
    });
  }

  async load(page: number) {
    const request = ++this.requestNumber;
    const filters = this.filter.getRawValue();
    const params = new URLSearchParams({page: String(page)});
    Object.entries(filters).forEach(([key, value]) => { if (value) params.set(key, String(value)); });
    this.page.busy.set(true);
    this.page.error.set('');
    try {
      const result = await this.page.api.list(params);
      if (this.destroyRef.destroyed || request !== this.requestNumber) return;
      this.queue.set(result);
      if (result.summary) {
        const metrics = await this.page.api.metrics(filters.openingId);
        if (!this.destroyRef.destroyed && request === this.requestNumber) this.metrics.set(metrics);
      }
    } catch (error) {
      if (!this.destroyRef.destroyed && request === this.requestNumber)
        this.page.error.set((error as Error).message);
    } finally {
      if (!this.destroyRef.destroyed && request === this.requestNumber) this.page.busy.set(false);
    }
  }
}

const actions: Record<string, {title: string; choices?: string[]; notes?: string; date?: string; slot?: boolean}> = {
  permission: {title: 'Check processing permission', choices: ['permit','deny'], notes: 'Policy reason (required if denied)'},
  completeness: {title: 'Record completeness', choices: ['complete','clarify','decline-clarification'],
    notes: 'Missing items or clarification decision', date: 'Response deadline (PKT, optional)'},
  'extend-clarification': {title: 'Extend clarification deadline', notes: 'Reason for extension', date: 'New response deadline (PKT)'},
  eligibility: {title: 'Record eligibility', choices: ['eligible','ineligible'], notes: 'Criteria checked and findings'},
  screening: {title: 'Submit screening scorecard', notes: 'Overall strengths and concerns'},
  shortlist: {title: 'Decide shortlist', choices: ['shortlist','decline'], notes: 'Decision reason'},
  'propose-slot': {title: 'Propose a 30-minute slot', date: 'Date and time (PKT)', notes: 'Location, link and instructions'},
  'slot-response': {title: 'Respond to a slot', choices: ['available','unavailable'], slot: true},
  'confirm-slot': {title: 'Confirm and send schedule', slot: true},
  'delay-followup': {title: 'Record scheduling follow-up', notes: 'Follow-up details'},
  'panel-rating': {title: 'Submit independent rating', notes: 'Assessment observations'},
  'panel-feedback': {title: 'Submit panel feedback', choices: ['recommend','do-not-recommend'], notes: 'Attendance and overall feedback'},
  recommendation: {title: 'Submit hiring recommendation', choices: ['recommend','do-not-recommend'], notes: 'Evidence and recommendation reason'},
  approval: {title: 'Record final authority decision', choices: ['approve','decline'], notes: 'Decision reason'},
  offer: {title: 'Prepare offer', notes: 'Offer letter and start details'},
  policy: {title: 'Determine policy outcome', choices: ['Pending','Rejected','Withdrawn'], notes: 'Policy reason', date: 'Next review date (PKT, optional)'},
  notify: {title: 'Send final outcome', notes: 'Applicant-facing message (optional for a decline or withdrawal)'},
  close: {title: 'Close application'}
};
function pakistanTime(value: string) {
  return value ? new Date(value + '+05:00').toISOString() : null;
}
@Component({imports: [DatePipe, RouterLink, ReactiveFormsModule, PageStatus, ApplicationForm], providers: [Page], template: `
<a routerLink="/queue">← Applications</a>
<page-status/>
@if (record(); as item) {
  <div class="heading"><p class="eyebrow">APPLICATION #{{item.id}} · {{item.opening.requiresAssessment ? 'CT1' : 'CT2'}}</p>
    <h1>{{item.opening.title}}</h1><div class="tags"><span class="tag">{{label(item.stage)}}</span>
    @if (item.outcome) { <span class="tag">{{item.outcome}}</span> }
    @if (item.late) { <span class="tag">Received after deadline</span> }</div>
  </div>
  <div class="detail-grid">
    <div class="stack">
      @if (item.panelRatingsPending) {
        <p class="alert" role="status">{{item.panelRatingsPending}} independent panel rating(s) outstanding.
          The panel lead can submit joint feedback once both ratings are recorded.</p>
      }
      @if (item.actions.length) {
        <section class="card stack"><h2>Available actions</h2>
          @if (item.actions.includes('correction')) {
            <p>See your <a routerLink="/inbox">inbox</a> for the items HR requested.
              @if (item.dueAt) { <strong>Respond by {{item.dueAt | date:'medium':'+0500'}} PKT.</strong> }
            </p>
            <application-form [opening]="item.opening" [detail]="item"/>
          } @else {
            <div class="tags">
            @for (action of item.actions; track action) {
              <button type="button" class="secondary" [class.selected]="action === selected()" [attr.aria-pressed]="action === selected()" [disabled]="page.busy()" (click)="choose(action)">{{actions[action].title}}</button>
            }
            </div>
            @if (spec(); as action) {
              <form [formGroup]="form" (ngSubmit)="submit()" class="stack">
                <h3>{{action.title}}</h3>
                @if (selected() === 'eligibility') {
                  <div class="alert">
                    <strong>Automatic eligibility checks</strong>
                    <p>Degree ({{item.opening.degree}}) · {{item.degreeMatches ? 'Meets rule' : 'Needs HR review'}}</p>
                    <p>Minimum semester ({{item.opening.minimumSemester}}) · {{item.semesterMatches ? 'Meets rule' : 'Below minimum'}}</p>
                    <small>Review the evidence and role-specific requirements before recording your decision.</small>
                  </div>
                  @if ((!item.degreeMatches || !item.semesterMatches) && form.value.choice === "eligible") {
                    <label>Policy exception justification <textarea formControlName="overrideReason" maxlength="1000"></textarea></label>
                  }
                }
                @if (selected() === "panel-rating") {
                  <fieldset formGroupName="ratings"><legend>Score each criterion from 1 to 5</legend>
                    @for (criterion of criteria(); track criterion) {
                      <label>{{criterion}} <select [formControlName]="criterion">
                        <option [ngValue]="0">Select rating</option>
                        @for (score of [1,2,3,4,5]; track score) { <option [ngValue]="score">{{score}}</option> }
                      </select></label>
                    }
                  </fieldset>
                } @else if (criteria().length) {
                  <fieldset formGroupName="findings"><legend>Criterion findings</legend>
                    @for (criterion of criteria(); track criterion) {
                      <label>{{criterion}} <textarea [formControlName]="criterion" maxlength="600"></textarea></label>
                    }
                  </fieldset>
                }
                @if (selected() === 'permission') { <p>{{item.opening.allowLate ? 'The opening allows late processing.' : 'The opening does not allow late processing.'}}</p> }
                @if (action.choices) {
                  <label>Decision <select formControlName="choice"><option value="">Choose a decision</option>
                    @for (choice of action.choices; track choice) {
                      @if (choice !== 'clarify' || item.opening.allowClarification) { <option [value]="choice">{{label(choice)}}</option> }
                    }
                  </select></label>
                }
                @if (action.notes) { <label>{{action.notes}} <textarea formControlName="notes" maxlength="4000"></textarea></label> }
                @if (action.date && (selected() !== "completeness" || form.value.choice === "clarify")) {
                  <label>{{action.date}} <input type="datetime-local" [attr.step]="selected() === 'propose-slot' ? 1800 : 60" formControlName="at"></label>
                }
                @if (action.slot) { <label>Proposed slot <select formControlName="slotId"><option value="">Choose a slot</option>
                  @for (slot of item.slots; track slot.id) { @if (!slot.confirmed) {
                    <option [value]="slot.id">{{slot.start | date:'medium':'+0500'}} PKT · {{slot.place}}</option>
                  } }
                </select></label> }
                <button [disabled]="page.busy() || form.invalid || (!!action.choices && !form.value.choice) || (!!action.slot && !form.value.slotId) || (selected() === 'extend-clarification' && !form.value.at) || (selected() === 'eligibility' && form.value.choice === 'eligible' && (!item.degreeMatches || !item.semesterMatches) && !form.value.overrideReason?.trim())">Save action</button>
              </form>
            }
          }
        </section>
      }
      @if (item.offer) { <section class="card offer"><h2>Internship offer</h2><p class="preserve">{{item.offer}}</p><button (click)="print()">Print offer</button></section> }
      @if (item.slots.length) { <section class="card"><h2>Assessment schedule</h2>
        @for (slot of item.slots; track slot.id) {
          <div class="record"><strong>{{slot.start | date:'medium':'+0500'}} PKT · {{slot.confirmed ? 'Confirmed' : 'Proposed'}}</strong>
          <p>{{slot.place}}</p>
          <small>Applicant {{availability(slot.applicantAvailable)}} · Panel {{availability(slot.panelAvailable)}}</small></div>
        }
      </section> }
      <section class="card"><h2>Application history</h2>
        @for (event of item.events; track $index) {
          <div class="record"><strong>{{event.publicText || label(event.action || '')}}{{event.reviewer ? " · " + event.reviewer : ""}}</strong>
          <small> · {{event.at | date:'medium':'+0500'}}</small>
          @if (event.notes) { <p class="preserve">{{event.notes}}</p> }</div>
        }
      </section>
    </div>
    <aside class="stack">
      <section class="card"><h2>Applicant details</h2><p><strong>{{item.name}}</strong></p><p>{{item.phone}}</p>
        <p>{{item.degree}} · Semester {{item.semester}}</p><p>{{item.skills}}</p>
        <small>Received {{item.receivedAt | date:'medium':'+0500'}} PKT</small>
        @if (item.dueAt) { <p>Follow-up due {{item.dueAt | date:'medium':'+0500'}} PKT</p> }
      </section>
      <section class="card"><h2>Documents</h2><p class="muted">Required: {{item.opening.documents}}</p>
        @for (doc of item.documents; track doc.id) {
          <div class="record document-row">
          <div><strong>{{doc.kind}}</strong><small>Uploaded {{doc.uploadedAt | date:'short':'+0500'}} PKT</small></div>
          <a class="button secondary compact" [href]="'/api/applications/' + item.id + '/documents/' + doc.id"
            [attr.aria-label]="'Download ' + doc.kind + ' (PDF)'">Download PDF</a>
          </div>
        } @empty { <p>No files submitted yet.</p> }
      </section>
    </aside>
  </div>
}`})
class CasePage {
  page = inject(Page); actions = actions; label = label;
  id = Number(this.page.route.snapshot.paramMap.get('id'));
  record = signal<CaseDetail | null>(null);
  selected = signal('');
  form = inject(FormBuilder).nonNullable.group({choice: '', notes: '', at: '', slotId: '', overrideReason: '', findings: new FormRecord<FormControl<string>>({}), ratings: new FormRecord<FormControl<number>>({})});
  spec() { return this.selected() ? actions[this.selected()] : undefined; }
  ngOnInit() { return this.page.run(() => this.refresh()); }
  async refresh() { this.record.set(await this.page.api.detail(this.id)); }
  criteria() {
    const opening = this.record()?.opening;
    const text = this.selected() === "screening" ? opening?.screeningCriteria :
      ["panel-feedback", "panel-rating"].includes(this.selected()) ? opening?.assessmentCriteria : "";
    return [...new Set((text || "").split(/[;\n]/).map(criterion => criterion.trim()).filter(Boolean))];
  }
  choose(action: string) {
    this.selected.set(action);
    this.form.reset();
    const findings = new FormRecord<FormControl<string>>({});
    const ratings = new FormRecord<FormControl<number>>({});
    for (const criterion of this.criteria()) {
      if (action === "panel-rating")
        ratings.addControl(criterion, new FormControl(0, {nonNullable: true, validators: Validators.min(1)}));
      else
        findings.addControl(criterion, new FormControl("", {nonNullable: true, validators: Validators.required}));
    }
    this.form.setControl("findings", findings);
    this.form.setControl("ratings", ratings);
  }
  print() { window.print(); }
  availability(value: boolean | null) { return value === null ? 'awaiting reply' : value ? 'available' : 'unavailable'; }
  submit() { return this.page.run(async () => {
    const {choice, notes, at, slotId, findings, overrideReason, ratings} = this.form.getRawValue();
    try {
      await this.page.api.action(this.id, this.selected(), {
        version: this.record()?.version, choice, notes, findings, overrideReason, ratings, slotId: slotId ? Number(slotId) : null, at: pakistanTime(at)
      });
    } catch (error) {
      if ((error as Error).message.includes('application changed')) await this.refresh();
      throw error;
    }
    if (this.page.api.user()?.role === 'EvaluationPanel' && this.selected() === 'panel-feedback') {
      await this.page.router.navigateByUrl('/queue');
      return;
    }
    await this.refresh();
    this.choose('');
    this.page.notice.set('Action recorded.');
  }); }
}

@Component({imports: [RouterLink, DatePipe, PageStatus], providers: [Page], template: `
<div class="heading"><h1>Inbox</h1><p>Application updates, reminders and decisions.</p></div>
<page-status/><div class="stack">
@for (message of messages(); track message.id) {
  <article class="card"><span class="tag">{{message.readAt ? 'Read' : 'New'}}</span>
  <h2>{{label(message.kind)}} · <a [routerLink]="['/cases', message.caseId]">Application #{{message.caseId}}</a></h2>
  <p class="preserve">{{message.text}}</p><p class="muted">{{message.sentAt | date:'medium':'+0500'}} PKT</p>
  @if (!message.readAt) { <button class="secondary" [disabled]="page.busy()" (click)="read(message.id)">Mark as read</button> }</article>
} @empty { @if (!page.busy()) { <p>No messages yet.</p> } }
</div>`})
class Inbox {
  page = inject(Page); label = label;
  messages = signal<Message[]>([]);
  ngOnInit() { return this.page.run(async () => this.messages.set(await this.page.api.inbox())); }
  read(id: number) { return this.page.run(async () => { await this.page.api.read(id); this.messages.set(await this.page.api.inbox()); }); }
}

@Component({imports: [ReactiveFormsModule, DatePipe, PageStatus], providers: [Page], template: `
<div class="heading"><h1>Manage openings</h1><p>{{manager ? 'Define the criteria HR will publish.' : 'Publish openings that are ready for applicants.'}}</p></div>
<page-status/>
<div class="stack">
@for (opening of openings(); track opening.id) {
  <div class="card toolbar manage-row"><strong>{{opening.title}}</strong><span class="tag">{{opening.publishedAt ? 'Published' : 'Draft'}}</span>
  <span>{{opening.deadline | date:'medium':'+0500'}} PKT</span>
  @if (!manager && !opening.publishedAt) { <button [disabled]="page.busy()" (click)="publish(opening.id)">Publish</button> }</div>
} @empty { @if (!page.busy()) { <p>No openings have been defined yet.</p> } }
@if (manager) {
  <form class="card stack" [formGroup]="form" (ngSubmit)="save()"><h2>Define an opportunity</h2>
    <label>Title <input formControlName="title" maxlength="120"></label>
    <label>Role description <textarea formControlName="description" maxlength="4000"></textarea></label>
    <div class="fields"><label>Required degree <input formControlName="degree"></label>
    <label>Minimum semester <input type="number" min="1" max="16" formControlName="minimumSemester"></label></div>
    <label>Skills or other requirements <textarea formControlName="skills"></textarea></label>
    <label>Required document names, separated by commas <input formControlName="documents" maxlength="300"></label>
    <label>Screening criteria (one per line) <textarea formControlName="screeningCriteria"></textarea></label>
    <label>Application deadline (PKT) <input type="datetime-local" formControlName="deadline"></label>
    <label class="check"><input type="checkbox" formControlName="allowLate"> Policy allows late processing</label>
    <label class="check"><input type="checkbox" formControlName="allowClarification"> Policy allows clarification</label>
    <label class="check"><input type="checkbox" formControlName="requiresAssessment"> Interview or assessment required</label>
    <label>Approving authority <select formControlName="authorityId"><option value="">Select approver</option>
    @for (person of authorities(); track person.id) { <option [value]="person.id">{{person.email}}</option> }</select></label>
    @if (form.value.requiresAssessment) {
      <label>Assessment criteria (one per line) <textarea formControlName="assessmentCriteria"></textarea></label>
      <label>Panel representative <select formControlName="panelId"><option value="">Select panel representative</option>
      @for (person of panel(); track person.id) { <option [value]="person.id">{{person.email}}</option> }</select></label>
      <label>Second panel reviewer (optional) <select formControlName="secondaryPanelId"><option value="">Use one panel representative</option>
      @for (person of panel(); track person.id) {
        @if (person.id !== form.value.panelId) { <option [value]="person.id">{{person.email}}</option> }
      }</select></label>
      @if (form.value.secondaryPanelId) { <small>Both reviewers rate independently before the lead submits joint feedback.</small> }
    }
    <button [disabled]="page.busy() || form.invalid">Save draft</button>
  </form>
}
</div>`})
class Manage {
  page = inject(Page);
  get manager() { return this.page.api.user()?.role === 'HiringManager'; }
  openings = signal<Opening[]>([]);
  authorities = signal<Assignment[]>([]);
  panel = signal<Assignment[]>([]);
  form = inject(FormBuilder).nonNullable.group({
    title: ['', Validators.required], description: ['', Validators.required], degree: ['', Validators.required],
    minimumSemester: [1, [Validators.min(1), Validators.max(16)]], skills: '', documents: ['', Validators.required],
    screeningCriteria: ['', Validators.required], assessmentCriteria: '', requiresAssessment: false, allowLate: false,
    allowClarification: true, deadline: ['', Validators.required], authorityId: ['', Validators.required], panelId: '', secondaryPanelId: ''
  });
  ngOnInit() { return this.page.run(async () => {
    this.openings.set(await this.page.api.staffOpenings());
    if (this.manager) {
      const result = await this.page.api.assignments();
      this.authorities.set(result.authorities); this.panel.set(result.panel);
    }
  }); }
  save() { return this.page.run(async () => {
    const value = this.form.getRawValue();
    await this.page.api.saveOpening({...value, deadline: pakistanTime(value.deadline)});
    this.form.reset();
    this.openings.set(await this.page.api.staffOpenings());
    this.page.notice.set('Draft saved for HR publication.');
  }); }
  publish(id: number) { return this.page.run(async () => {
    await this.page.api.publish(id); this.openings.set(await this.page.api.staffOpenings());
    this.page.notice.set('Opening published.');
  }); }
}

const signedIn: CanActivateFn = () => inject(Api).user() ? true : inject(Router).parseUrl('/login');
const openingStaff: CanActivateFn = () => ['HR', 'HiringManager'].includes(inject(Api).user()?.role || '')
  ? true : inject(Router).parseUrl('/queue');

bootstrapApplication(App, {providers: [
  provideHttpClient(withInterceptors([safeErrors])),
  provideAppInitializer(async () => {
    const api = inject(Api);
    await api.restore();
    try { await api.csrf(); } catch { /* Sign-in will retry the token request. */ }
  }),
  provideRouter([
    {path: 'openings', component: Openings}, {path: 'openings/:id', component: OpeningPage},
    {path: 'login', component: Login}, {path: 'queue', component: QueuePage, canActivate: [signedIn]},
    {path: 'cases/:id', component: CasePage, canActivate: [signedIn]},
    {path: 'inbox', component: Inbox, canActivate: [signedIn]},
    {path: 'manage', component: Manage, canActivate: [signedIn, openingStaff]},
    {path: '', pathMatch: 'full', redirectTo: 'openings'}, {path: '**', redirectTo: 'openings'}
  ])
]});







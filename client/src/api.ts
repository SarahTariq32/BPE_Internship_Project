import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { catchError, firstValueFrom, throwError } from 'rxjs';
import { Assignment, CaseDetail, Message, Opening, Queue, User } from './models';

export const safeErrors: HttpInterceptorFn = (request, next) => next(request).pipe(
  catchError((error: HttpErrorResponse) => {
    const problem = error.error;
    const fields = problem?.errors ? Object.values(problem.errors).flat().join(' ') : '';
    const message = error.status === 0 ? 'Cannot reach the portal. Check the connection and try again.'
      : error.status >= 500 ? "We couldn't complete this action." : fields || problem?.title || 'The action could not be completed.';
    return throwError(() => new Error(problem?.traceId && error.status >= 500
      ? message + ' Reference ' + problem.traceId : message));
  })
);

@Injectable({providedIn: 'root'})
export class Api {
  private http = inject(HttpClient);
  user = signal<User | null>(null);
  private get<T>(url: string) { return firstValueFrom(this.http.get<T>('/api' + url)); }
  private post<T = void>(url: string, data: unknown = {}) { return firstValueFrom(this.http.post<T>('/api' + url, data)); }
  async restore() {
    try { this.user.set(await this.get<User>('/auth/me')); }
    catch { this.user.set(null); }
  }
  csrf() { return this.get('/auth/csrf'); }
  async login(email: string, password: string, register: boolean) {
    await this.csrf();
    if (register) await this.post('/auth/register', {email, password});
    await this.post('/auth/login', {email, password});
    await this.csrf();
    this.user.set(await this.get<User>('/auth/me'));
  }
  async logout() {
    await this.post('/auth/logout');
    this.user.set(null);
    await this.csrf();
  }
  openings() { return this.get<Opening[]>('/opportunities'); }
  opening(id: number) { return this.get<Opening>('/opportunities/' + id); }
  staffOpenings() { return this.get<Opening[]>('/opportunities/staff'); }
  assignments() { return this.get<{authorities: Assignment[]; panel: Assignment[]}>('/opportunities/assignments'); }
  publish(id: number) { return this.post('/opportunities/' + id + '/publish'); }
  saveOpening(data: unknown) { return this.post('/opportunities', data); }
  list(params: URLSearchParams) { return this.get<Queue>('/applications?' + params); }
  detail(id: number) { return this.get<CaseDetail>('/applications/' + id); }
  apply(data: FormData) { return this.post<{id: number}>('/applications/', data); }
  correct(id: number, data: FormData) { return this.post('/applications/' + id + '/correction', data); }
  action(id: number, action: string, data: unknown) { return this.post('/applications/' + id + '/actions/' + action, data); }
  metrics(openingId = "") {
    const query = new URLSearchParams();
    if (openingId) query.set("openingId", openingId);
    return this.get<{name: string; met: number; total: number; target: string}[]>("/reports?" + query);
  }
  inbox() { return this.get<Message[]>('/inbox'); }
  read(id: number) { return this.post('/inbox/' + id + '/read'); }
}

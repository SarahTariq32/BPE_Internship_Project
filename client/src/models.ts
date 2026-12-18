export type Role = 'Applicant' | 'HR' | 'HiringManager' | 'EvaluationPanel' | 'ApprovingAuthority';
export interface User { id: string; role: Role; }
export interface Opening {
  id: number; title: string; description: string; degree: string; minimumSemester: number;
  skills: string; documents: string; screeningCriteria: string; assessmentCriteria: string;
  requiresAssessment: boolean; allowLate: boolean; allowClarification: boolean; deadline: string; publishedAt: string;
}
export interface CaseRow {
  id: number; title: string; stage: string; stageAt: string; receivedAt: string;
  dueAt: string | null; outcome: string | null; requiresAssessment: boolean;
}
export interface Queue {
  items: CaseRow[]; total: number; page: number; pageSize: number; overdueCount: number;
  summary: {stage: string; count: number}[] | null;
  outcomes: {outcome: string; count: number}[] | null;
}
export interface CaseDetail {
  id: number; opening: Opening; name: string; phone: string; degree: string; semester: number;
  skills: string; late: boolean; stage: string; stageAt: string; receivedAt: string; closedAt: string | null;
  outcome: string | null; offer: string | null; dueAt: string | null; version: string;
  degreeMatches: boolean; semesterMatches: boolean; eligibilityCheckedAt: string | null; panelRatingsPending: number; actions: string[];
  events: {action: string | null; publicText: string | null; notes: string | null; at: string; reviewer: string | null}[];
  documents: {id: number; kind: string; uploadedAt: string}[];
  slots: {id: number; start: string; place: string; applicantAvailable: boolean | null;
    panelAvailable: boolean | null; confirmed: boolean}[];
}
export interface Message { id: number; caseId: number; kind: string; text: string; sentAt: string; readAt: string | null; }
export interface Assignment { id: string; email: string; }



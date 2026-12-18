export enum TicketPriority {
  Low = 0,
  Medium = 1,
  High = 2,
  Critical = 3,
}

export enum TicketStatus {
  Open = 0,
  InProgress = 1,
  Blocked = 2,
  Review = 3,
  Done = 4,
  Cancelled = 5,
}

export type TicketStatusName = keyof typeof TicketStatus;
export type TicketPriorityName = keyof typeof TicketPriority;

export interface TicketSummary {
  id: string;
  ticketNumber: string;
  title: string;
  priority: TicketPriorityName;
  status: TicketStatusName;
  assigneeId: string | null;
  assigneeName: string | null;
  authorName: string;
  createdAt: string;
  dueAt?: string | null;
}

export interface CreateTicketRequest {
  groupId: string;
  title: string;
  description: string;
  priority: TicketPriority;
}

export interface CreateTicketResponse {
  ticketId: string;
  ticketNumber: string;
}

export interface TicketComment {
  id: string;
  authorName: string;
  text: string;
  createdAt: string;
}

export interface TicketHistoryEntry {
  id: string;
  changedBy: string;
  eventType: string;
  oldValue: string | null;
  newValue: string | null;
  createdAt: string;
}

export interface TicketDetails {
  id: string;
  ticketNumber: string;
  title: string;
  description: string;
  status: TicketStatusName;
  priority: TicketPriorityName;
  createdBy: string;
  assignee: string;
  createdAt: string;
  updatedAt: string;
  completedAt: string | null;
  dueAt?: string | null;
  comments: TicketComment[];
  history: TicketHistoryEntry[];
}

export interface TicketEntry {
  groupId: string;
  groupName: string;
  ticket: TicketSummary;
}

export interface TicketColumn {
  status: TicketStatusName;
  label: string;
}

export const TICKET_COLUMNS: TicketColumn[] = [
  { status: 'Open', label: 'Открытые' },
  { status: 'InProgress', label: 'В работе' },
  { status: 'Blocked', label: 'Заблокированные' },
  { status: 'Review', label: 'На проверке' },
  { status: 'Done', label: 'Выполненные' },
  { status: 'Cancelled', label: 'Отменённые' },
];

export const STATUS_TRANSITIONS: Record<TicketStatusName, TicketStatusName[]> = {
  Open: ['InProgress', 'Cancelled'],
  InProgress: ['Blocked', 'Review', 'Done'],
  Blocked: ['InProgress'],
  Review: ['InProgress', 'Done'],
  Done: [],
  Cancelled: [],
};

export function statusToValue(status: TicketStatusName): TicketStatus {
  return TicketStatus[status];
}

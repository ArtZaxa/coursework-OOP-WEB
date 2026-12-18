import { Service, inject } from '@angular/core';
import { HttpService } from './http.service';
import { CreateTicketRequest, CreateTicketResponse, TicketDetails, TicketStatus, TicketSummary } from '../interfaces/ticket.model';

// Сервис содержит HTTP-операции одного функционального раздела приложения.
@Service()
export class TicketsService {
  private http = inject(HttpService);

  getGroupTickets(groupId: string) {
    return this.http.get<TicketSummary[]>(`/tickets/group/${groupId}`);
  }

  getById(ticketId: string) {
    return this.http.get<TicketDetails>(`/tickets/${ticketId}`);
  }

  create(data: CreateTicketRequest) {
    return this.http.post<CreateTicketResponse>('/tickets', data);
  }

  claim(ticketId: string) {
    return this.http.patch<{ message: string }>(`/tickets/${ticketId}/claim`, {});
  }

  changeStatus(ticketId: string, newStatus: TicketStatus) {
    return this.http.patch<{ message: string }>(`/tickets/${ticketId}/status`, { newStatus });
  }

  addComment(ticketId: string, text: string) {
    return this.http.post<{ message: string }>(`/tickets/${ticketId}/comments`, { text });
  }
}

import { Service, inject } from '@angular/core';
import { HttpService } from './http.service';
import { GroupInvitation } from '../interfaces/invitation.model';

// Сервис содержит HTTP-операции одного функционального раздела приложения.
@Service()
export class InvitationsService {
  private http = inject(HttpService);

  getMine() {
    return this.http.get<GroupInvitation[]>('/invitations');
  }

  accept(invitationId: string) {
    return this.http.post<{ message: string }>(`/invitations/${invitationId}/accept`, {});
  }

  decline(invitationId: string) {
    return this.http.post<{ message: string }>(`/invitations/${invitationId}/decline`, {});
  }
}

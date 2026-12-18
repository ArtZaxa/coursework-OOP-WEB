import { Service, inject } from '@angular/core';
import { HttpService } from './http.service';
import { CreateGroupRequest, CreateGroupResponse, GroupDirectoryUser, GroupMember, WorkGroup } from '../interfaces/group.model';

// Сервис содержит HTTP-операции одного функционального раздела приложения.
@Service()
export class GroupsService {
  private http = inject(HttpService);

  getMine() {
    return this.http.get<WorkGroup[]>('/groups');
  }

  create(data: CreateGroupRequest) {
    return this.http.post<CreateGroupResponse>('/groups', data);
  }

  getMembers(groupId: string) {
    return this.http.get<GroupMember[]>(`/groups/${groupId}/members`);
  }

  // Сервер отбирает доступные аккаунты по имени, фамилии или email.
  getDirectory(groupId: string, search: string) {
    const query = encodeURIComponent(search.trim());
    return this.http.get<GroupDirectoryUser[]>(`/groups/${groupId}/directory?search=${query}`);
  }

  invite(groupId: string, email: string) {
    return this.http.post<{ message: string }>(`/groups/${groupId}/invitations`, { email });
  }

  promote(groupId: string, userId: string) {
    return this.http.post<{ message: string }>(`/groups/${groupId}/members/${userId}/promote`, {});
  }

  demote(groupId: string, userId: string) {
    return this.http.post<{ message: string }>(`/groups/${groupId}/members/${userId}/demote`, {});
  }

  remove(groupId: string, userId: string) {
    return this.http.delete<{ message: string }>(`/groups/${groupId}/members/${userId}`);
  }
}

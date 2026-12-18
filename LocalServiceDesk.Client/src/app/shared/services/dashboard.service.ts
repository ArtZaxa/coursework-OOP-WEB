import { Service, inject, signal } from '@angular/core';
import { WorkGroup } from '../interfaces/group.model';
import { TicketEntry } from '../interfaces/ticket.model';
import { GroupsService } from './groups.service';
import { TicketsService } from './tickets.service';
import { getApiErrorMessage } from '../utils/api-error';

@Service()
export class DashboardService {
  private groupsService = inject(GroupsService);
  private ticketsService = inject(TicketsService);

  groups = signal<WorkGroup[]>([]);
  entries = signal<TicketEntry[]>([]);
  loading = signal(false);
  errorMessage = signal('');

  // Сначала загружается список групп, затем для каждой группы отдельно запрашиваются задачи.
  // Сначала загружаются группы пользователя, затем задачи каждой группы.
  // Счётчик завершённых запросов позволяет собрать общий список без дополнительных RxJS-операторов.
  load(): void {
    this.loading.set(true);
    this.errorMessage.set('');

    this.groupsService.getMine().subscribe({
      next: groups => {
        this.groups.set(groups);

        if (groups.length === 0) {
          this.entries.set([]);
          this.loading.set(false);
          return;
        }

        const allEntries: TicketEntry[] = [];
        let loadedGroups = 0;
        let hasError = false;

        groups.forEach(group => {
          this.ticketsService.getGroupTickets(group.id).subscribe({
            next: tickets => {
              tickets.forEach(ticket => allEntries.push({
                groupId: group.id,
                groupName: group.name,
                ticket,
              }));
            },
            error: error => {
              hasError = true;
              this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить задачи.'));
              this.loading.set(false);
            },
            complete: () => {
              loadedGroups++;
              if (loadedGroups === groups.length && !hasError) {
                this.entries.set(allEntries);
                this.loading.set(false);
              }
            },
          });
        });
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить группы.'));
        this.loading.set(false);
      },
    });
  }
}

import { Pipe, PipeTransform } from '@angular/core';
import { TicketStatusName } from '../interfaces/ticket.model';

@Pipe({ name: 'statusLabel', standalone: true })
export class StatusLabelPipe implements PipeTransform {
  transform(status: TicketStatusName | string | null | undefined): string {
    const labels: Record<string, string> = {
      Open: 'Открыта',
      InProgress: 'В работе',
      Blocked: 'Заблокирована',
      Review: 'На проверке',
      Done: 'Выполнена',
      Cancelled: 'Отменена',
    };
    return status ? labels[status] ?? status : '—';
  }
}

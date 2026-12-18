import { Pipe, PipeTransform } from '@angular/core';
import { TicketPriorityName } from '../interfaces/ticket.model';

@Pipe({ name: 'priorityLabel', standalone: true })
export class PriorityLabelPipe implements PipeTransform {
  transform(priority: TicketPriorityName | string | null | undefined): string {
    const labels: Record<string, string> = {
      Low: 'Низкий',
      Medium: 'Средний',
      High: 'Высокий',
      Critical: 'Критический',
    };
    return priority ? labels[priority] ?? priority : '—';
  }
}

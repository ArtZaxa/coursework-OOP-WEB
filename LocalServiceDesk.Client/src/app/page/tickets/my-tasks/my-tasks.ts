import { Component, OnInit, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { TicketEntry } from '../../../shared/interfaces/ticket.model';
import { AuthService } from '../../../shared/services/auth.service';
import { DashboardService } from '../../../shared/services/dashboard.service';
import { PriorityLabelPipe } from '../../../shared/pipes/priority-label.pipe';
import { StatusLabelPipe } from '../../../shared/pipes/status-label.pipe';

@Component({
  imports: [RouterLink, DatePipe, PriorityLabelPipe, StatusLabelPipe],
  templateUrl: './my-tasks.html',
  styleUrl: './my-tasks.css',
})
export class MyTasksPage implements OnInit {
  private dashboard = inject(DashboardService);
  private auth = inject(AuthService);

  loading = this.dashboard.loading;
  errorMessage = this.dashboard.errorMessage;
  // В список попадают только задачи, назначенные текущему пользователю.
  tasks = computed<TicketEntry[]>(() => {
    const userId = this.auth.currentUser()?.id;
    return this.dashboard.entries()
      .filter(entry => entry.ticket.assigneeId === userId)
      .sort((a, b) => new Date(b.ticket.createdAt).getTime() - new Date(a.ticket.createdAt).getTime());
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.dashboard.load();
  }
}

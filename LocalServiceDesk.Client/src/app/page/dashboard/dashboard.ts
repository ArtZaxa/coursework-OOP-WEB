import { Component, OnInit, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../shared/services/auth.service';
import { DashboardService } from '../../shared/services/dashboard.service';
import { PriorityLabelPipe } from '../../shared/pipes/priority-label.pipe';
import { StatusLabelPipe } from '../../shared/pipes/status-label.pipe';

@Component({
  imports: [RouterLink, DatePipe, PriorityLabelPipe, StatusLabelPipe],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class DashboardPage implements OnInit {
  private dashboard = inject(DashboardService);
  private auth = inject(AuthService);

  loading = this.dashboard.loading;
  errorMessage = this.dashboard.errorMessage;

  // Показатели обзора вычисляются из групп и задач, уже полученных от сервера.
  overview = computed(() => {
    const groups = this.dashboard.groups();
    const entries = this.dashboard.entries();
    const userId = this.auth.currentUser()?.id;

    return {
      groups,
      openCount: entries.filter(item => item.ticket.status === 'Open').length,
      inProgressCount: entries.filter(item => item.ticket.status === 'InProgress').length,
      doneCount: entries.filter(item => item.ticket.status === 'Done').length,
      myTasks: entries.filter(item => item.ticket.assigneeId === userId),
      freeTasks: entries.filter(item => item.ticket.assigneeId === null),
      recentTickets: [...entries]
        .sort((a, b) => new Date(b.ticket.createdAt).getTime() - new Date(a.ticket.createdAt).getTime())
        .slice(0, 6),
    };
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.dashboard.load();
  }


  getRandomAngle(): string {
    const angle = (Math.random() * 8 - 5).toFixed(2);
    return `${angle}deg`;
  }
}

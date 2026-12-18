import { Component, input, output } from '@angular/core';
import { ToastMessage } from '../../services/notification.service';

@Component({
  selector: 'app-toast-container',
  templateUrl: './toast-container.html',
  styleUrl: './toast-container.css',
})
export class ToastContainerComponent {
  // Данные уведомлений поступают от родительского компонента через signal input.
  toasts = input<ToastMessage[]>([]);

  // Событие закрытия передаётся родителю через signal output.
  dismiss = output<number>();
}

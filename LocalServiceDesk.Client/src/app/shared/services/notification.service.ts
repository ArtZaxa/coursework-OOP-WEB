import { Service, signal } from '@angular/core';

// Тип и содержимое сообщения определяют его оформление и текст в интерфейсе.
export type ToastKind = 'success' | 'error' | 'info';

export interface ToastMessage {
  id: number;
  kind: ToastKind;
  title: string;
  message: string;
}

@Service()
export class NotificationService {
  // Список уведомлений хранится в signal и обновляется после каждого действия.
  toasts = signal<ToastMessage[]>([]);
  private nextId = 1;

  success(message: string): void {
    this.show('success', 'Готово', message);
  }

  error(message: string): void {
    this.show('error', 'Ошибка', message);
  }

  info(message: string): void {
    this.show('info', 'Информация', message);
  }

  dismiss(id: number): void {
    this.toasts.update(items => items.filter(item => item.id !== id));
  }

  private show(kind: ToastKind, title: string, message: string): void {
    this.toasts.update(items => [...items, { id: this.nextId++, kind, title, message }]);
  }
}

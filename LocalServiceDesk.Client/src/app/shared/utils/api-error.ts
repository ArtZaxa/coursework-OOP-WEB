import { HttpErrorResponse } from '@angular/common/http';

export function getApiErrorMessage(error: unknown, fallback = 'Не удалось выполнить операцию. Попробуйте ещё раз.'): string {
  if (!(error instanceof HttpErrorResponse)) {
    return error instanceof Error ? error.message : fallback;
  }

  if (error.status === 0) {
    return 'Не удалось связаться с сервером. Проверьте, запущен ли ASP.NET API.';
  }

  const body: unknown = error.error;
  if (typeof body === 'string' && body.trim()) return body;

  if (Array.isArray(body)) {
    const messages = body
      .map((item: unknown) => {
        if (typeof item === 'object' && item !== null && 'description' in item) {
          return String((item as { description: unknown }).description);
        }
        return '';
      })
      .filter(Boolean);
    if (messages.length) return messages.join(' ');
  }

  if (typeof body === 'object' && body !== null) {
    const data = body as Record<string, unknown>;
    if (typeof data['detail'] === 'string') return data['detail'];
    if (typeof data['message'] === 'string') return data['message'];
    if (typeof data['title'] === 'string') return data['title'];
    if (data['errors'] && typeof data['errors'] === 'object') {
      const errors = Object.values(data['errors'] as Record<string, unknown>).flatMap(value =>
        Array.isArray(value) ? value.map(String) : [String(value)],
      );
      if (errors.length) return errors.join(' ');
    }
  }

  if (error.status === 401) return 'Сессия завершена или у вас нет доступа. Войдите снова.';
  if (error.status === 403) return 'Недостаточно прав для выполнения этого действия.';
  if (error.status === 404) return 'Запрашиваемая запись не найдена.';
  if (error.status === 409) return 'Данные уже изменились. Обновите страницу и попробуйте снова.';
  return fallback;
}

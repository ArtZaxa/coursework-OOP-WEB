import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../shared/services/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

@Component({
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './login.html',
  styleUrl: '../auth.css',
})
export class LoginPage {
  private fb = inject(FormBuilder);
  private auth = inject(AuthService);
  private router = inject(Router);
  private notifications = inject(NotificationService);

  loading = signal(false);
  submitted = signal(false);
  errorMessage = signal('');

  // Форма входа проверяет обязательные поля и формат адреса электронной почты.
  form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
  });

  trimEmail(): void {
    this.form.controls.email.setValue(this.form.controls.email.value.trim());
  }

  showError(name: 'email' | 'password'): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || this.submitted());
  }

  fieldError(name: 'email' | 'password'): string {
    const control = this.form.controls[name];
    if (control.hasError('required')) return name === 'email' ? 'Укажите email.' : 'Введите пароль.';
    if (control.hasError('email')) return 'Проверьте формат email.';
    if (control.hasError('minlength')) return 'Пароль должен содержать не менее 8 символов.';
    if (control.hasError('maxlength')) return 'Введено слишком много символов.';
    return '';
  }

  // Отправка выполняется только после проверки формы на клиенте.
  submit(): void {
    this.submitted.set(true);
    this.errorMessage.set('');
    this.form.controls.email.setValue(this.form.controls.email.value.trim().toLowerCase());

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.auth.login(this.form.getRawValue()).subscribe({
      next: user => {
        this.auth.setUser(user);
        this.notifications.success('Вход выполнен.');
        this.loading.set(false);
        const page = user.systemRole === 'RootAdministrator' ? '/root/registrations' : '/dashboard/overview';
        this.router.navigateByUrl(page);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось выполнить вход.'));
        this.loading.set(false);
      },
    });
  }
}

import { Component, OnInit, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../shared/services/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

// Проверяет, что поле после удаления пробелов не осталось пустым.
function notBlank(control: AbstractControl): ValidationErrors | null {
  return String(control.value ?? '').trim().length > 0 ? null : { blank: true };
}

// Сравнивает пароль и его подтверждение.
function passwordsMatch(control: AbstractControl): ValidationErrors | null {
  const password = control.get('password')?.value;
  const confirmPassword = control.get('confirmPassword')?.value;
  if (!password || !confirmPassword) return null;
  return password === confirmPassword ? null : { passwordMismatch: true };
}

@Component({
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './register.html',
  styleUrl: '../auth.css',
})
export class RegisterPage implements OnInit {
  private fb = inject(FormBuilder);
  private auth = inject(AuthService);
  private notifications = inject(NotificationService);

  statusLoading = signal(true);
  registrationEnabled = signal(false);
  loading = signal(false);
  success = signal(false);
  submitted = signal(false);
  errorMessage = signal('');

  // Поля формы проверяются отдельно, а совпадение паролей — на уровне всей формы.
  form = this.fb.nonNullable.group({
    firstName: ['', [Validators.required, notBlank, Validators.minLength(2), Validators.maxLength(80), Validators.pattern(/^[\p{L}\p{M}][\p{L}\p{M}\s'-]*$/u)]],
    lastName: ['', [Validators.required, notBlank, Validators.minLength(2), Validators.maxLength(80), Validators.pattern(/^[\p{L}\p{M}][\p{L}\p{M}\s'-]*$/u)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128), Validators.pattern(/^(?=.*\p{Ll})(?=.*\p{Lu})(?=.*\p{Nd}).+$/u)]],
    confirmPassword: ['', Validators.required],
  }, { validators: passwordsMatch });

  ngOnInit(): void {
    this.auth.getRegistrationStatus().subscribe({
      next: status => {
        this.registrationEnabled.set(status.allowPublicRegistration);
        this.statusLoading.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось проверить состояние регистрации.'));
        this.statusLoading.set(false);
      },
    });
  }

  trimEmail(): void {
    this.form.controls.email.setValue(this.form.controls.email.value.trim());
  }

  showError(name: 'firstName' | 'lastName' | 'email' | 'password' | 'confirmPassword'): boolean {
    const control = this.form.controls[name];
    const mismatch = name === 'confirmPassword' && this.form.hasError('passwordMismatch');
    return (control.invalid || mismatch) && (control.touched || this.submitted());
  }

  fieldError(name: 'firstName' | 'lastName' | 'email' | 'password' | 'confirmPassword'): string {
    const control = this.form.controls[name];
    if (name === 'confirmPassword' && this.form.hasError('passwordMismatch')) return 'Пароли не совпадают.';

    if (control.hasError('required') || control.hasError('blank')) {
      const messages = {
        firstName: 'Введите имя.',
        lastName: 'Введите фамилию.',
        email: 'Укажите email.',
        password: 'Введите пароль.',
        confirmPassword: 'Повторите пароль.',
      };
      return messages[name];
    }

    if (control.hasError('email')) return 'Проверьте формат email.';
    if (control.hasError('minlength')) {
      return name === 'password' ? 'Пароль должен содержать не менее 8 символов.' : 'Введите не менее 2 символов.';
    }
    if (control.hasError('pattern')) {
      return name === 'password'
        ? 'Добавьте заглавную и строчную буквы и хотя бы одну цифру.'
        : 'Используйте буквы, пробелы, дефис или апостроф.';
    }
    if (control.hasError('maxlength')) return 'Введено слишком много символов.';
    return '';
  }

  // Перед отправкой удаляются лишние пробелы из имени и email.
  submit(): void {
    this.submitted.set(true);
    this.errorMessage.set('');
    this.form.controls.firstName.setValue(this.form.controls.firstName.value.trim());
    this.form.controls.lastName.setValue(this.form.controls.lastName.value.trim());
    this.form.controls.email.setValue(this.form.controls.email.value.trim().toLowerCase());

    if (this.form.invalid || !this.registrationEnabled()) {
      this.form.markAllAsTouched();
      return;
    }

    const values = this.form.getRawValue();
    this.loading.set(true);
    this.auth.register({
      firstName: values.firstName,
      lastName: values.lastName,
      email: values.email,
      password: values.password,
    }).subscribe({
      next: () => {
        this.success.set(true);
        this.loading.set(false);
        this.notifications.success('Заявка на регистрацию создана.');
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось отправить заявку.'));
        this.loading.set(false);
      },
    });
  }
}

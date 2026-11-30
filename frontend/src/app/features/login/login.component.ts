
import { Component, inject, signal } from '@angular/core';
import {
  FormBuilder,
  ReactiveFormsModule,
  Validators
} from '@angular/forms';
import { Router } from '@angular/router';

import {
  AuthService,
  ApiError
} from '../../core/auth.service';

import {
  ToastService
} from '../../core/ui.service';

import {
  AppIconComponent
} from '../../shared/app-icon.component';

@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    AppIconComponent
  ],
  templateUrl: './login.html',
  styleUrl: './login.scss'
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly fb = inject(FormBuilder);

  readonly currentYear = new Date().getFullYear();

  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly showPassword = signal(false);

  readonly form = this.fb.nonNullable.group({
    email: ['', [
      Validators.required,
      Validators.email
    ]],
    password: ['', [
      Validators.required,
      Validators.minLength(8)
    ]]
  });

  togglePassword(): void {
    this.showPassword.update(v => !v);
  }

  fieldError(control: 'email' | 'password'): string | null {
    const c = this.form.controls[control];

    if (c.pristine) {
      return null;
    }

    if (control === 'email') {
      return c.hasError('required')
        ? 'Email wajib diisi.'
        : c.hasError('email')
          ? 'Format email tidak valid.'
          : null;
    }

    return c.hasError('required')
      ? 'Password wajib diisi.'
      : c.hasError('minlength')
        ? 'Password minimal 8 karakter.'
        : null;
  }

  async submit(): Promise<void> {
    this.error.set(null);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { email, password } = this.form.getRawValue();

    this.busy.set(true);

    try {
      const user = await this.auth.login(
        email.trim(),
        password
      );

      this.toast.success(
        `Selamat datang, ${user.displayName}.`
      );

      await this.router.navigate(['/dashboard']);

    } catch (err) {
      this.error.set(
        err instanceof ApiError
          ? err.message
          : 'Gagal masuk. Coba lagi.'
      );

      this.form.controls.password.reset('');

    } finally {
      this.busy.set(false);
    }
  }
}
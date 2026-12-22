import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { AccessKey } from './access-key';
import { Api, errorText } from './api';

@Component({
  selector: 'app-sign-in',
  template: `
    <form (submit)="submit($event, key.value.trim())">
      <h1>WhatsApp Demo</h1>
      <label>
        Access key
        <input #key type="password" autocomplete="current-password" required />
      </label>
      <p class="muted">This is the App:AccessKey value you set for the backend.</p>
      @if (error(); as text) {
        <p class="error" role="alert">{{ text }}</p>
      }
      <button class="primary" [disabled]="busy()">{{ busy() ? 'Checking…' : 'Open inbox' }}</button>
    </form>
  `,
  styles: `
    :host {
      display: grid;
      place-items: center;
      min-height: 100dvh;
      padding: 20px;
    }
    form {
      display: grid;
      gap: 16px;
      width: min(380px, 100%);
    }
    h1 {
      font-size: 26px;
      letter-spacing: -0.02em;
    }
  `,
})
export class SignIn {
  private readonly api = inject(Api);
  private readonly accessKey = inject(AccessKey);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected async submit(event: Event, key: string) {
    event.preventDefault();
    if (!key || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.checkKey(key);
      this.accessKey.set(key);
    } catch (error) {
      const wrongKey = error instanceof HttpErrorResponse && error.status === 401;
      this.error.set(wrongKey ? 'That key is not right.' : errorText(error));
    } finally {
      this.busy.set(false);
    }
  }
}

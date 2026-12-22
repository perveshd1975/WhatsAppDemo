import { Component, computed, inject } from '@angular/core';
import { AccessKey } from './access-key';
import { Inbox } from './inbox';
import { SignIn } from './sign-in';

@Component({
  selector: 'app-root',
  imports: [Inbox, SignIn],
  template: `
    @if (signedIn()) {
      <app-inbox />
    } @else {
      <app-sign-in />
    }
  `,
})
export class App {
  private readonly accessKey = inject(AccessKey);
  protected readonly signedIn = computed(() => !!this.accessKey.value());
}

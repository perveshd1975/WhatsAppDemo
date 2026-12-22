import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { Api, Conversation, displayName, errorText, Message } from './api';
import { Chat } from './chat';
import { TemplateForm } from './template-form';

const REFRESH_MS = 3000;

@Component({
  selector: 'app-inbox',
  imports: [Chat, DatePipe, TemplateForm],
  templateUrl: './inbox.html',
  styleUrl: './inbox.css',
})
export class Inbox {
  private readonly api = inject(Api);

  protected readonly conversations = signal<Conversation[]>([]);
  protected readonly messages = signal<Message[]>([]);
  protected readonly loaded = signal(false);
  protected readonly error = signal('');
  protected readonly composing = signal(false);
  protected readonly selectedId = signal<number | null>(null);
  protected readonly selected = computed(() =>
    this.conversations().find((c) => c.id === this.selectedId()),
  );
  protected readonly displayName = displayName;

  constructor() {
    let timer: ReturnType<typeof setTimeout>;
    let stopped = false;
    const loop = async () => {
      await this.refresh();
      if (!stopped) timer = setTimeout(loop, REFRESH_MS);
    };
    loop();
    inject(DestroyRef).onDestroy(() => {
      stopped = true;
      clearTimeout(timer);
    });
  }

  protected open(id: number) {
    this.composing.set(false);
    if (this.selectedId() === id) return;
    this.selectedId.set(id);
    this.messages.set([]);
    this.refresh();
  }

  protected compose() {
    this.selectedId.set(null);
    this.composing.set(true);
  }

  protected back() {
    this.selectedId.set(null);
    this.composing.set(false);
  }

  /** Shows a message that was just sent, without waiting for the next refresh. */
  protected async sent(message: Message) {
    this.open(message.conversationId);
    await this.refresh();
  }

  private async refresh() {
    try {
      const id = this.selectedId();
      const [conversations, messages] = await Promise.all([
        this.api.conversations(),
        id === null ? null : this.api.messages(id),
      ]);
      this.conversations.set(conversations);
      this.error.set('');
      this.loaded.set(true);

      // Ignore the messages if another conversation was opened in the meantime.
      if (id === null || messages === null || id !== this.selectedId()) return;
      const current = conversations.find((c) => c.id === id);
      if (!current) {
        this.back(); // It was merged into another conversation.
        return;
      }
      this.messages.set(messages);
      if (current.unreadCount > 0 && document.visibilityState === 'visible') {
        await this.api.markRead(id);
        this.conversations.update((all) =>
          all.map((c) => (c.id === id ? { ...c, unreadCount: 0 } : c)),
        );
      }
    } catch (error) {
      this.error.set(errorText(error));
    }
  }
}

import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { Api, Conversation, displayName, displayPhone, errorText, Message } from './api';
import { TemplateForm } from './template-form';

const STATUS_LABELS: Record<Message['status'], string> = {
  pending: 'Sending',
  accepted: 'Accepted by WhatsApp',
  sent: 'Sent',
  delivered: 'Delivered',
  read: 'Read',
  failed: 'Not delivered',
  received: '',
};

@Component({
  selector: 'app-chat',
  imports: [DatePipe, TemplateForm],
  templateUrl: './chat.html',
  styleUrl: './chat.css',
})
export class Chat {
  private readonly api = inject(Api);
  private readonly log = viewChild.required<ElementRef<HTMLElement>>('log');

  readonly conversation = input.required<Conversation>();
  readonly messages = input.required<Message[]>();
  readonly sent = output<Message>();
  readonly back = output<void>();

  /** Unsent text, kept per conversation so switching does not lose it or send it to the wrong person. */
  private readonly drafts = signal<Record<number, string>>({});
  protected readonly draft = computed(() => this.drafts()[this.conversation().id] ?? '');
  protected readonly busy = signal(false);
  protected readonly failure = signal<{ conversationId: number; text: string } | null>(null);

  // The conversation object is replaced on every refresh, so this is checked again every few seconds.
  protected readonly canReply = computed(() => {
    const endsAt = this.conversation().replyWindowEndsAt;
    return endsAt !== null && new Date(endsAt).getTime() > Date.now();
  });
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly displayName = displayName;
  protected readonly displayPhone = displayPhone;

  private readonly lastMessageId = computed(() => this.messages().at(-1)?.id);

  constructor() {
    // Scroll down only when there is a new message, so refreshes do not disturb someone reading back.
    effect(() => {
      this.lastMessageId();
      const element = this.log().nativeElement;
      setTimeout(() => (element.scrollTop = element.scrollHeight));
    });
  }

  protected setDraft(conversationId: number, text: string) {
    this.drafts.update((all) => ({ ...all, [conversationId]: text }));
  }

  protected onEnter(event: Event) {
    const key = event as KeyboardEvent;
    if (key.shiftKey || key.isComposing) return;
    this.reply(event);
  }

  protected async reply(event: Event) {
    event.preventDefault();
    const { id } = this.conversation();
    const text = this.draft().trim();
    if (!text || this.busy()) return;
    this.busy.set(true);
    this.failure.set(null);
    try {
      const message = await this.api.reply(id, text);
      this.setDraft(id, '');
      if (this.conversation().id === id) this.sent.emit(message);
    } catch (error) {
      this.failure.set({ conversationId: id, text: errorText(error) });
    } finally {
      this.busy.set(false);
    }
  }
}

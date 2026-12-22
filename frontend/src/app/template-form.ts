import { Component, computed, inject, input, output, signal, WritableSignal } from '@angular/core';
import { Api, errorText, Message, Template } from './api';

type Values = Record<string, string>;

/** Picks an approved template, fills in its values and sends it. */
@Component({
  selector: 'app-template-form',
  templateUrl: './template-form.html',
  styleUrl: './template-form.css',
})
export class TemplateForm {
  private readonly api = inject(Api);

  /** Leave out to start a new conversation, which asks for a phone number. */
  readonly conversationId = input<number>();
  readonly sent = output<Message>();

  protected readonly templates = signal<Template[] | null>(null);
  protected readonly template = signal<Template | null>(null);
  protected readonly phone = signal('');
  protected readonly headerValues = signal<Values>({});
  protected readonly bodyValues = signal<Values>({});
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly preview = computed(() => {
    const template = this.template();
    if (!template) return '';
    return [
      fill(template.header, this.headerValues()),
      fill(template.body, this.bodyValues()),
      template.footer,
    ]
      .filter(Boolean)
      .join('\n\n');
  });

  constructor() {
    this.load();
  }

  protected async load() {
    this.error.set('');
    try {
      const templates = await this.api.templates();
      this.templates.set(templates);
      this.choose(templates.find((t) => !t.unsupportedReason) ?? null);
    } catch (error) {
      this.error.set(errorText(error));
    }
  }

  protected choose(template: Template | null) {
    this.template.set(template);
    this.headerValues.set({});
    this.bodyValues.set({});
  }

  protected setValue(values: WritableSignal<Values>, name: string, value: string) {
    values.update((all) => ({ ...all, [name]: value }));
  }

  protected async submit(event: Event) {
    event.preventDefault();
    const template = this.template();
    if (!template || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const conversationId = this.conversationId();
      const message = await this.api.sendTemplate({
        ...(conversationId === undefined ? { phone: this.phone() } : { conversationId }),
        templateName: template.name,
        language: template.language,
        headerValues: this.headerValues(),
        bodyValues: this.bodyValues(),
      });
      this.choose(template); // Clears the values, so the same message is not sent twice by accident.
      this.sent.emit(message);
    } catch (error) {
      this.error.set(errorText(error));
    } finally {
      this.busy.set(false);
    }
  }
}

function fill(text: string | null, values: Values): string {
  return (text ?? '').replace(/\{\{\s*(\w+)\s*\}\}/g, (match, name) => values[name] || match);
}

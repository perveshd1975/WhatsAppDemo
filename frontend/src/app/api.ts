import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Conversation {
  id: number;
  phone: string | null;
  name: string | null;
  lastText: string | null;
  lastInbound: boolean;
  lastMessageAt: string;
  unreadCount: number;
  replyWindowEndsAt: string | null;
}

export interface Message {
  id: number;
  conversationId: number;
  inbound: boolean;
  text: string;
  templateName: string | null;
  status: 'pending' | 'accepted' | 'sent' | 'failed' | 'delivered' | 'read' | 'received';
  error: string | null;
  createdAt: string;
}

export interface Template {
  name: string;
  language: string;
  header: string | null;
  body: string;
  footer: string | null;
  headerParameters: string[];
  bodyParameters: string[];
  unsupportedReason: string | null;
}

export interface SendTemplateRequest {
  phone?: string;
  conversationId?: number;
  templateName: string;
  language: string;
  headerValues: Record<string, string>;
  bodyValues: Record<string, string>;
}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  /** Resolves when the key is right, and rejects when it is not. */
  checkKey(key: string) {
    return firstValueFrom(
      this.http.get('/api/conversations', { headers: { 'X-Access-Key': key } }),
    );
  }

  conversations() {
    return firstValueFrom(this.http.get<Conversation[]>('/api/conversations'));
  }

  messages(conversationId: number) {
    return firstValueFrom(
      this.http.get<Message[]>(`/api/conversations/${conversationId}/messages`),
    );
  }

  markRead(conversationId: number) {
    return firstValueFrom(this.http.post(`/api/conversations/${conversationId}/read`, null));
  }

  reply(conversationId: number, text: string) {
    return firstValueFrom(
      this.http.post<Message>(`/api/conversations/${conversationId}/messages`, { text }),
    );
  }

  templates() {
    return firstValueFrom(this.http.get<Template[]>('/api/templates'));
  }

  sendTemplate(request: SendTemplateRequest) {
    return firstValueFrom(this.http.post<Message>('/api/templates/send', request));
  }
}

/** The reason a call failed, in words that can be shown on screen. */
export function errorText(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    // The API explains problems in "detail". The dev server answers 5xx without it when the API is down.
    if (typeof error.error?.detail === 'string') return error.error.detail;
    if (error.status === 0 || error.status >= 500) {
      return 'Could not reach the backend. Check that it is running.';
    }
  }
  return 'Something went wrong. Please try again.';
}

export function displayName(conversation: Conversation): string {
  return conversation.name ?? displayPhone(conversation);
}

export function displayPhone(conversation: Conversation): string {
  return conversation.phone ? `+${conversation.phone}` : 'Number hidden';
}

import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AccessKey, accessKeyInterceptor } from './access-key';
import { Conversation, Template } from './api';
import { App } from './app';
import { Chat } from './chat';
import { TemplateForm } from './template-form';

describe('WhatsApp demo', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([accessKeyInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('asks for the access key first', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('app-sign-in')).toBeTruthy();
    expect(fixture.nativeElement.querySelector('app-inbox')).toBeNull();
  });

  it('forgets the access key when the backend rejects it', async () => {
    const accessKey = TestBed.inject(AccessKey);
    accessKey.set('old-key');
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const request = http.expectOne('/api/conversations');
    expect(request.request.headers.get('X-Access-Key')).toBe('old-key');
    request.flush(null, { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(accessKey.value()).toBeNull());
  });

  it('previews and sends a template', async () => {
    const template: Template = {
      name: 'order_update',
      language: 'en',
      header: null,
      body: 'Hi {{1}}',
      footer: null,
      headerParameters: [],
      bodyParameters: ['1'],
      unsupportedReason: null,
    };
    const fixture = TestBed.createComponent(TemplateForm);
    fixture.componentRef.setInput('conversationId', 7);
    fixture.detectChanges();
    http.expectOne('/api/templates').flush([template]);
    const element: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(element.querySelector('input')).toBeTruthy();
    });

    const input = element.querySelector('input')!;
    input.value = 'Asha';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(element.querySelector('.preview')?.textContent).toBe('Hi Asha');

    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    expect(http.expectOne('/api/templates/send').request.body).toEqual({
      conversationId: 7,
      templateName: 'order_update',
      language: 'en',
      headerValues: {},
      bodyValues: { '1': 'Asha' },
    });
  });

  it('offers a free reply only while the 24-hour window is open', () => {
    const conversation: Conversation = {
      id: 1,
      phone: '919876543210',
      name: 'Asha',
      lastText: 'Hi',
      lastInbound: true,
      lastMessageAt: new Date().toISOString(),
      unreadCount: 0,
      replyWindowEndsAt: new Date(Date.now() + 60_000).toISOString(),
    };
    const fixture = TestBed.createComponent(Chat);
    fixture.componentRef.setInput('conversation', conversation);
    fixture.componentRef.setInput('messages', []);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('textarea')).toBeTruthy();

    const closed = { ...conversation, replyWindowEndsAt: new Date(Date.now() - 1).toISOString() };
    fixture.componentRef.setInput('conversation', closed);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('textarea')).toBeNull();
    expect(fixture.nativeElement.querySelector('app-template-form')).toBeTruthy();
  });
});

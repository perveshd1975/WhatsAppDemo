import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { catchError, throwError } from 'rxjs';

const STORAGE_KEY = 'whatsapp-demo-access-key';

/** Holds the access key until the browser tab is closed. */
@Injectable({ providedIn: 'root' })
export class AccessKey {
  readonly value = signal(sessionStorage.getItem(STORAGE_KEY));

  set(key: string) {
    sessionStorage.setItem(STORAGE_KEY, key);
    this.value.set(key);
  }

  clear() {
    sessionStorage.removeItem(STORAGE_KEY);
    this.value.set(null);
  }
}

export const accessKeyInterceptor: HttpInterceptorFn = (request, next) => {
  const accessKey = inject(AccessKey);
  const key = accessKey.value();
  const authorized =
    key && !request.headers.has('X-Access-Key')
      ? request.clone({ setHeaders: { 'X-Access-Key': key } })
      : request;

  return next(authorized).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) accessKey.clear();
      return throwError(() => error);
    }),
  );
};

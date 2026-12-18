import { HttpInterceptorFn } from '@angular/common/http';
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const token = localStorage.getItem('dairy_token');
  if (!token || token === 'undefined' || token === 'null' || req.url.includes('/api/auth/') || req.url.includes('/health')) return next(req);
  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};

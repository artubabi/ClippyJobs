import { HttpContextToken } from '@angular/common/http';

export const NOTIFY_ON_ERROR = new HttpContextToken<boolean>(() => true);

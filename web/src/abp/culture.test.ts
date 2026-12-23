import { expect, it } from 'vitest';
import { syncCultureCookie } from './culture';

it.each([
  ['zh-CN', 'zh-Hans'],
  ['zh-TW', 'zh-Hant'],
  ['en-US', 'en'],
  ['ja-JP', 'ja-JP'],
])('切换到 %s 时，登录页能读到整体编码的文化和 UI 文化', (locale, culture) => {
  syncCultureCookie(locale);

  expect(document.cookie.split('; ')).toContain(
    `.AspNetCore.Culture=c%3D${culture}%7Cuic%3D${culture}`,
  );
});

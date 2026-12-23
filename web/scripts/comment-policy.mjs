export const suppression =
  /(?:eslint|stylelint|biome|tslint|prettier)[- ](?:disable|ignore)|@ts-(?:ignore|nocheck|expect-error)|#pragma\s+warning\s+disable|\bnoqa\b/i;

export function isExternalConstraint(text) {
  if (suppression.test(text)) return false;
  const parts = /^外部约束：([^\r\n]{8,}?)。修改风险：([^\r\n]{8,})。$/u.exec(
    text,
  );
  return Boolean(
    parts &&
      parts[1] !== parts[2] &&
      !/(?:TODO|FIXME|待补充|背景原因|具体原因|可观察后果|修改风险：.*修改风险：)/i.test(
        text,
      ),
  );
}

export function isLicense(text) {
  if (suppression.test(text)) return false;
  const notice = text.replace(/^\s*\*\s?/gm, '').trim();
  return (
    /^SPDX-License-Identifier:\s*[A-Za-z0-9.+-]+(?:\s+(?:AND|OR|WITH)\s+[A-Za-z0-9.+-]+)*$/.test(
      notice,
    ) ||
    /^Copyright\s+(?:\(c\)\s*|©\s*)?\d{4}(?:[-–]\d{4})?\s+\S[^\r\n]*$/i.test(
      notice,
    ) ||
    /^(?:@license\s+)?(?:MIT License|Apache License|Redistribution and use in source and binary forms|Copyright [^\r\n]+)[\s\S]*?(?:Permission is hereby granted, free of charge|www\.apache\.org\/licenses\/LICENSE-2\.0|THIS SOFTWARE IS PROVIDED BY)/i.test(
      notice,
    )
  );
}

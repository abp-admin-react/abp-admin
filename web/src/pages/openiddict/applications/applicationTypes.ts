export const clientTypes = { public: '公开', confidential: '机密' };
export const consentTypes = {
  implicit: '隐式同意',
  explicit: '显式同意',
  external: '外部同意',
  systematic: '每次确认',
};

export function protocolOptions(labels: Record<string, string>) {
  return Object.entries(labels).map(([value, label]) => ({
    value,
    label: `${label}（${value}）`,
  }));
}

import { expect, onTestFinished, vi } from 'vitest';

export function expectConsoleWarnings(...calls: [string, ...unknown[]][]) {
  const originalWarn = console.warn;
  const warn = vi.spyOn(console, 'warn');
  for (const expected of calls) {
    warn.mockImplementationOnce((...args) => {
      if (
        args.length !== expected.length ||
        args.some((arg, i) => !Object.is(arg, expected[i]))
      ) {
        originalWarn(...args);
      }
    });
  }
  onTestFinished(() => {
    try {
      expect(warn.mock.calls).toHaveLength(calls.length);
      for (const [index, expected] of calls.entries()) {
        const actual = warn.mock.calls[index];
        expect(actual).toHaveLength(expected.length);
        for (const [i, arg] of expected.entries()) {
          expect(actual[i]).toBe(arg);
        }
      }
    } finally {
      warn.mockRestore();
    }
  });
}

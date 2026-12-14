import { describe, expect, it } from 'vitest';
import { currencySign, money } from './money';

describe('money', () => {
  it('shows amounts in the currency of the server', () => {
    expect(money(0.4249, 'EUR')).toBe('€0.42');
    expect(money(1_250, 'USD')).toBe('$1,250.00');
    expect(currencySign('EUR')).toBe('€');
  });

  it('does not round a small amount to nothing', () => {
    expect(money(0.0009, 'EUR')).toBe('<€0.01');
    expect(money(0, 'EUR')).toBe('€0.00');
  });
});

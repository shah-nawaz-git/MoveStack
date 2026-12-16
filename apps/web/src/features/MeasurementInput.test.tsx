import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { afterEach, describe, expect, it } from 'vitest';
import type { UnitSystem } from '../api/types';
import { MeasurementInput } from './MeasurementInput';

function Harness({ initialSystem = 'metric' as UnitSystem }) {
  const [mm, setMm] = useState<number | null>(1778);
  const [system, setSystem] = useState<UnitSystem>(initialSystem);
  return (
    <div>
      <MeasurementInput
        kind="length"
        value={mm}
        onChange={setMm}
        system={system}
        unitLabel="Width unit"
      />
      <output data-testid="canonical">{mm ?? 'null'}</output>
      <button type="button" onClick={() => setSystem(system === 'metric' ? 'imperial' : 'metric')}>
        toggle
      </button>
    </div>
  );
}

afterEach(cleanup);

describe('MeasurementInput', () => {
  it('switching units re-renders the text without changing the canonical value', async () => {
    const user = userEvent.setup();
    render(<Harness />);
    const input = screen.getByRole('textbox');
    expect(input).toHaveValue('177.8');
    expect(screen.getByTestId('canonical')).toHaveTextContent('1778');

    await user.click(screen.getByRole('button', { name: 'toggle' }));
    expect(input).toHaveValue('70');
    expect(screen.getByTestId('canonical')).toHaveTextContent('1778');

    await user.click(screen.getByRole('button', { name: 'toggle' }));
    expect(input).toHaveValue('177.8');
    expect(screen.getByTestId('canonical')).toHaveTextContent('1778');

    // Per-field unit selector: metres, still exact.
    await user.selectOptions(screen.getByRole('combobox', { name: 'Width unit' }), 'm');
    expect(input).toHaveValue('1.778');
    expect(screen.getByTestId('canonical')).toHaveTextContent('1778');
  });

  it('typing updates the canonical value and rejects garbage without clobbering it', async () => {
    const user = userEvent.setup();
    render(<Harness />);
    const input = screen.getByRole('textbox');
    await user.clear(input);
    await user.type(input, '45,5');
    expect(screen.getByTestId('canonical')).toHaveTextContent('455');
    await user.type(input, 'x');
    expect(screen.getByTestId('canonical')).toHaveTextContent('null');
    await user.clear(input);
    await user.type(input, '5\'10"');
    expect(screen.getByTestId('canonical')).toHaveTextContent('1778');
  });
});

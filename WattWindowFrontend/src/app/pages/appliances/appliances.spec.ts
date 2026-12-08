import { ApplianceDto, SmartPlugDto } from '../../models/api.models';
import { energyKWh, formatDuration, formatKWh, formatWindow, hhmm, plugLabel, scheduleBlocker, toApiTime, windowMinutes } from './appliances';

const appliance = (over: Partial<ApplianceDto> = {}): ApplianceDto => ({
  id: 1, userId: 1, smartPlugId: 9, name: 'Dishwasher', runtimeMinutes: 120, powerWatts: 1800,
  earliestStartLocal: '20:00:00', latestEndLocal: '07:00:00', baselineStartLocal: '18:00:00', isEnabled: true, ...over,
});
const plug = (over: Partial<SmartPlugDto> = {}): SmartPlugDto => ({
  id: 9, userId: 1, name: 'Kitchen plug', commandTopic: 'c', stateTopic: 's', isSimulated: true, isEnabled: true, isOn: false,
  lastStateUpdateUtc: null, ...over,
});

describe('appliance helpers', () => {
  it('measures windows like the backend, including past midnight and all day', () => {
    expect(windowMinutes('08:00', '20:00')).toBe(720);
    expect(windowMinutes('22:00:00', '06:00:00')).toBe(480);
    expect(windowMinutes('07:00', '07:00')).toBe(1440);
    expect(formatWindow('22:00:00', '06:00:00')).toBe('22:00–06:00 (past midnight)');
    expect(formatWindow('07:00', '07:00')).toBe('07:00–07:00 (all day)');
    expect(formatWindow('08:00', '20:00')).toBe('08:00–20:00');
  });

  it('converts between the time input and the API format', () => {
    expect(hhmm('06:30:00')).toBe('06:30');
    expect(toApiTime('06:30')).toBe('06:30:00');
    expect(toApiTime('06:30:00')).toBe('06:30:00');
  });

  it('formats durations and energy', () => {
    expect([formatDuration(45), formatDuration(120), formatDuration(150)]).toEqual(['45 min', '2 h', '2 h 30 min']);
    expect(energyKWh(150, 2000)).toBe(5);
    expect(formatKWh(energyKWh(90, 1500))).toBe('2.25 kWh');
  });

  it('names the plug and says why an appliance cannot be scheduled', () => {
    expect(plugLabel(null, [plug()])).toBe('No smart plug');
    expect(plugLabel(9, [plug()])).toBe('Kitchen plug');
    expect(plugLabel(9, [plug({ isEnabled: false })])).toBe('Kitchen plug (disabled)');
    expect(plugLabel(9, undefined)).toBe('Smart plug #9');

    expect(scheduleBlocker(appliance(), [plug()])).toBe('');
    expect(scheduleBlocker(appliance(), undefined)).toBe('');
    expect(scheduleBlocker(appliance({ isEnabled: false }), [plug()])).toMatch(/Disabled/);
    expect(scheduleBlocker(appliance({ smartPlugId: null }), [])).toMatch(/No smart plug/);
    expect(scheduleBlocker(appliance(), [plug({ isEnabled: false })])).toMatch(/plug is disabled/);
  });
});

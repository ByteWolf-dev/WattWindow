import { execFileSync } from 'node:child_process';
import { USER_PREFIX } from './helpers';

/**
 * Deletes the test users and everything they created from the development database.
 * The API has no account deletion, so this goes through psql in the `wattwindow-db` container.
 */
export default function teardown(): void {
  const container = process.env['E2E_DB_CONTAINER'] ?? 'wattwindow-db';
  const dbUser = process.env['E2E_DB_USER'] ?? 'postgres';
  const users = `SELECT "Id" FROM "Users" WHERE "Username" LIKE '${USER_PREFIX.replace('_', '\\_')}%'`;
  const appliances = `SELECT "Id" FROM "Appliances" WHERE "UserId" IN (${users})`;
  const runs = `SELECT "Id" FROM "ScheduledRuns" WHERE "ApplianceId" IN (${appliances})`;
  const sql = [
    `DELETE FROM "SwitchCommands" WHERE "ScheduledRunId" IN (${runs});`,
    `DELETE FROM "ScheduledRuns" WHERE "ApplianceId" IN (${appliances});`,
    `DELETE FROM "Appliances" WHERE "UserId" IN (${users});`,
    `DELETE FROM "SmartPlugs" WHERE "UserId" IN (${users});`,
    `DELETE FROM "UserAchievements" WHERE "UserId" IN (${users});`,
    `DELETE FROM "Users" WHERE "Id" IN (${users});`,
  ].join(' ');
  try {
    execFileSync('docker', ['exec', container, 'psql', '-U', dbUser, '-d', 'WattWindow', '-q', '-c', sql], { stdio: 'pipe' });
  } catch (err) {
    console.warn(`E2E cleanup skipped (${container} not reachable): ${(err as Error).message.split('\n')[0]}`);
  }
}

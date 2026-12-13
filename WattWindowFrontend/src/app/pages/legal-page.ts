import { Component } from '@angular/core';
import { PageHeader } from '../shared/page-header/page-header';

/** The site operator, shown in the Impressum and as the data controller. */
const OPERATOR = {
  name: 'Fabian Baitura',
  place: 'Traun, Austria',
  email: 'fabianbaituraworkmail@gmail.com',
};

/** Impressum (MedienG §25, ECG §5) and privacy policy (GDPR) in one page, readable without signing in. */
@Component({
  selector: 'app-legal-page',
  imports: [PageHeader],
  styles: `
    section { max-width: 70ch; margin-bottom: 2rem; }
    h2 { font-size: 1.15rem; margin: 1.5rem 0 0.5rem; }
    ul { padding-left: 1.25rem; }
    li + li { margin-top: 0.35rem; }
  `,
  template: `
    <app-page-header heading="Legal notice and privacy" />

    <section aria-labelledby="impressum">
      <h2 id="impressum">Impressum</h2>
      <p>
        {{ operator.name }}<br />
        {{ operator.place }}<br />
        Email: <a [href]="'mailto:' + operator.email">{{ operator.email }}</a>
      </p>
      <p>Purpose of this site: a non-commercial demo of a software project, part of a personal developer portfolio.</p>
    </section>

    <section aria-labelledby="privacy">
      <h2 id="privacy">Privacy policy</h2>
      <p>The controller under the GDPR is {{ operator.name }}, contact as above.</p>

      <h2>What is stored</h2>
      <ul>
        <li>Your account: username and a salted hash of your password (never the password itself).</li>
        <li>What you enter in the app: appliances, smart plugs, scheduled runs, and the savings and achievements calculated from them.</li>
        <li>
          Technical logs: when you open the site, the server, its firewall and Cloudflare (which delivers the site) process your IP address and the requested page,
          to keep the service running and to block attacks. These logs are kept only as long as needed for that and then deleted.
        </li>
      </ul>

      <h2>Legal basis</h2>
      <p>
        Account and app data: providing the service you signed up for (Art. 6(1)(b) GDPR). Technical logs: our legitimate interest in a secure, working site
        (Art. 6(1)(f) GDPR).
      </p>

      <h2>Cookies</h2>
      <p>
        Only cookies the app needs to work: one that keeps you signed in, and two that protect forms against cross-site request forgery. No analytics, no
        advertising, no tracking, so no consent banner is needed.
      </p>

      <h2>Other services</h2>
      <p>
        Electricity prices come from aWATTar. The server fetches them itself; nothing about you is sent there. No other third-party scripts, fonts or trackers
        are loaded. Cloudflare (USA, covered by the EU-US Data Privacy Framework) passes the site's traffic on to the server.
      </p>

      <h2>How long data is kept</h2>
      <p>Account and app data until you delete the account. The shared demo account is reset every 24 hours.</p>

      <h2>Your rights</h2>
      <p>
        You can ask for access to your data, its correction or deletion, restriction of processing, a copy in a portable format, or object to processing.
        <strong>To delete your account and all its data, email <a [href]="'mailto:' + operator.email">{{ operator.email }}</a> from any address and name your
        username</strong>; it is done within 30 days. You can also complain to the Austrian data protection authority (Datenschutzbehörde, dsb.gv.at).
      </p>
    </section>
  `,
})
export class LegalPage {
  protected readonly operator = OPERATOR;
}

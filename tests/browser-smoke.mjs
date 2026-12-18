import { chromium } from 'playwright-core';
import assert from 'node:assert/strict';

const base = process.argv[2];
const password = process.env.Demo__Password;
const roleNames = { hr: 'hr', manager: 'hiringmanager', panel: 'evaluationpanel',
  authority: 'approvingauthority', candidate: 'candidate' };
const browser = await chromium.launch({ channel: process.env.BPE_BROWSER_CHANNEL || 'msedge', headless: true });
try {
  const pages = {};
  for (const [key, role] of Object.entries(roleNames)) {
    const context = await browser.newContext({ ignoreHTTPSErrors: true });
    const page = await context.newPage();
    page.setDefaultTimeout(12000);
    await page.goto(base + '/login');
    await page.getByLabel('Email address').fill(role + '@internship.example');
    await page.getByLabel('Password', { exact: true }).fill(password);
    await page.getByRole('button', { name: 'Sign in', exact: true }).click();
    await page.getByRole('button', { name: 'Sign out' }).waitFor();
    pages[key] = page;
  }

  async function apply(title) {
    const page = pages.candidate;
    await page.goto(base + '/openings');
    const card = page.getByRole('article').filter({ has: page.getByRole('heading', { name: title, exact: true }) });
    await card.getByRole('link', { name: 'View requirements' }).click();
    await page.getByLabel('Full name').fill('Browser Candidate');
    await page.getByLabel('Phone').fill('03000000000');
    await page.getByLabel('Degree program').fill('Computer Science');
    await page.getByLabel('Semester').fill('6');
    await page.getByLabel('CV', { exact: true }).setInputFiles({
      name: 'cv.pdf', mimeType: 'application/pdf',
      buffer: Buffer.from('%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\n')
    });
    await page.getByRole('button', { name: 'Submit application' }).click();
    await page.waitForURL(/\/cases\/\d+$/);
    return page.url().split('/').pop();
  }

  async function act(role, id, title, { decision, notes, date, slot, criteria } = {}) {
    const page = pages[role];
    await page.goto(base + '/cases/' + id);
    await page.getByRole('button', { name: title, exact: true }).click();
    const form = page.locator('form').filter({ has: page.getByRole('button', { name: 'Save action' }) });
    if (decision) await form.locator('select[formcontrolname=choice]').selectOption(decision);
    if (notes) await form.locator('textarea[formcontrolname=notes]').fill(notes);
    if (criteria) {
      for (const [criterion, finding] of Object.entries(criteria))
        await form.getByLabel(criterion, { exact: true }).fill(finding);
    }
    if (date) await form.locator('input[type=datetime-local]').fill(date);
    if (slot) await form.locator('select[formcontrolname=slotId]').selectOption({ index: slot });
    await form.getByRole('button', { name: 'Save action' }).click();
    if (title === 'Submit panel feedback') await page.waitForURL(/\/queue$/);
    else await page.getByText('Action recorded.', { exact: true }).waitFor();
  }

  async function prefix(id) {
    await act('hr', id, 'Check processing permission', { decision: 'permit' });
    await act('hr', id, 'Record completeness', { decision: 'complete' });
    await act('hr', id, 'Record eligibility', { decision: 'eligible', notes: 'Verified the requirements.' });
    await act('hr', id, 'Submit screening scorecard', { notes: 'Strong sample.',
      criteria: { 'Evidence quality and analytical ability': 'Relevant experience and clear rationale.' } });
    await act('manager', id, 'Decide shortlist', { decision: 'shortlist', notes: 'Published criteria met.' });
  }

  async function suffix(id) {
    await act('manager', id, 'Submit hiring recommendation', { decision: 'recommend', notes: 'Suitable for the role.' });
    await act('authority', id, 'Record final authority decision', { decision: 'approve', notes: 'Reviewed and approved.' });
    await act('hr', id, 'Prepare offer', { notes: 'Fictional internship offer for the browser test.' });
    await act('hr', id, 'Send final outcome');
    await act('hr', id, 'Close application');
    const page = pages.candidate;
    await page.goto(base + '/cases/' + id);
    await page.getByText('Closed', { exact: true }).waitFor();
    await page.getByRole('heading', { name: 'Internship offer' }).waitFor();
    await page.goto(base + '/inbox');
    const message = page.getByRole('article').filter({
      has: page.getByRole('link', { name: 'Application #' + id, exact: true })
    }).filter({ hasText: 'Fictional internship offer for the browser test.' });
    await message.waitFor();
    assert.equal(await message.count(), 1);
  }

  const manager = pages.manager;
  const hr = pages.hr;
  const applicant = pages.candidate;
  const publicationTitle = 'Quality assurance publication check';
  await manager.goto(base + '/manage');
  await manager.getByLabel('Title', { exact: true }).fill(publicationTitle);
  await manager.getByLabel('Role description').fill('Write acceptance checks for application forms, document access, and stage transitions. Compare expected and observed results, then produce defect reports with readable reproduction steps and clear evidence for the engineering team.');
  await manager.getByLabel('Required degree').fill('Computer Science');
  await manager.getByLabel('Minimum semester').fill('4');
  await manager.getByLabel('Required document names', { exact: false }).fill('CV');
  await manager.getByLabel('Screening criteria', { exact: false }).fill('Evidence quality\nCommunication');
  const deadline = new Date(Date.now() + 10 * 86400000).toISOString().slice(0,16);
  await manager.locator('[formcontrolname=deadline]').fill(deadline);
  await manager.locator('[formcontrolname=authorityId]').selectOption({ label: 'approvingauthority@internship.example' });
  await manager.getByRole('button', { name: 'Save draft' }).click();
  await manager.getByText('Draft saved for HR publication.').waitFor();
  await applicant.goto(base + '/openings');
  await applicant.getByRole('heading', { name: 'Assessment internship', exact: true }).waitFor();
  assert.equal(await applicant.getByRole('heading', { name: publicationTitle }).count(), 0);
  await hr.goto(base + '/manage');
  const draft = hr.locator('.manage-row').filter({ hasText: publicationTitle });
  await draft.getByText('Draft', { exact: true }).waitFor();
  await draft.getByRole('button', { name: 'Publish' }).click();
  await draft.getByText('Published', { exact: true }).waitFor();
  await applicant.reload();
  await applicant.getByRole('heading', { name: publicationTitle }).waitFor();
  const cards = await applicant.locator('.opening').evaluateAll(items =>
    items.map(item => ({height: item.getBoundingClientRect().height, top: item.getBoundingClientRect().top,
      bottom: item.querySelector('.button').getBoundingClientRect().bottom})));
  assert.ok(cards.length >= 3);
  assert.ok(cards.every(card => Math.abs(card.height - cards[0].height) < 1));
  assert.ok(cards.every(card => cards.filter(peer => peer.top === card.top).every(peer => Math.abs(peer.bottom - card.bottom) < 1)));
  await applicant.getByRole('button', { name: 'Dark mode' }).click();
  assert.equal(await applicant.locator('html').getAttribute('data-theme'), 'dark');
  await applicant.reload();
  await applicant.getByRole('button', { name: 'Light mode' }).waitFor();
  assert.equal(await applicant.locator('html').getAttribute('data-theme'), 'dark');
  await applicant.getByRole('button', { name: 'Light mode' }).click();
  assert.equal(await applicant.locator('html').getAttribute('data-theme'), 'light');
  await applicant.setViewportSize({ width: 390, height: 844 });
  await applicant.getByRole('heading', { name: publicationTitle }).waitFor();
  assert.equal(await applicant.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
  const mobileHeights = await applicant.locator(".opening").evaluateAll(items =>
    items.map(item => item.getBoundingClientRect().height));
  assert.ok(mobileHeights.every(height => Math.abs(height - mobileHeights[0]) < 1));
  await applicant.setViewportSize({ width: 1280, height: 800 });
  console.log('PASS manager drafts and HR publishes; opening cards align; theme persists; mobile opening layout fits');

  const ct2 = await apply('Portfolio internship');
  const queuePage = pages.hr;
  await queuePage.goto(base + '/queue');
  const reference = queuePage.getByRole('link', { name: '#' + ct2, exact: true });
  const stage = queuePage.locator('select[formcontrolname=stage]');
  const opening = queuePage.locator('select[formcontrolname=openingId]');
  const overdue = queuePage.getByRole('checkbox', { name: 'Due or overdue' });
  await reference.waitFor();
  await stage.selectOption('Permission');
  await opening.selectOption({ label: 'Portfolio internship' });
  await reference.waitFor();
  await opening.selectOption({ label: 'Assessment internship' });
  await reference.waitFor({ state: 'hidden' });
  await opening.selectOption({ label: 'Portfolio internship' });
  await reference.waitFor();
  await stage.selectOption('Closed');
  await reference.waitFor({ state: 'hidden' });
  await stage.selectOption('Permission');
  await reference.waitFor();
  await overdue.check();
  await queuePage.getByText('No due or overdue applications match.', { exact: false }).waitFor();
  await queuePage.getByRole('button', { name: 'Clear filters' }).click();
  await reference.waitFor();
  console.log('PASS Angular queue stage, opening, due-only and clear filters apply without refresh');
  await queuePage.setViewportSize({ width: 390, height: 844 });
  const view = queuePage.getByRole('link', { name: 'View details for application #' + ct2, exact: true });
  await view.waitFor();
  assert.equal(await queuePage.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
  await view.click();
  await queuePage.waitForURL(new RegExp('/cases/' + ct2 + '$'));
  const downloadLink = queuePage.getByRole('link', { name: 'Download CV (PDF)', exact: true });
  const downloaded = queuePage.waitForEvent('download');
  await downloadLink.click();
  assert.match((await downloaded).suggestedFilename(), /\.pdf$/);
  await queuePage.setViewportSize({ width: 1280, height: 800 });
  console.log('PASS visible View details and Download PDF controls on mobile');
  await prefix(ct2);
  await suffix(ct2);
  console.log('PASS Angular browser CT2 from submission through inbox and closure');

  const ct1 = await apply('Assessment internship');
  await prefix(ct1);
  const pk = new Date(Date.now() + (3 * 24 + 5) * 3600000).toISOString().slice(0, 13) + ':00';
  await act('hr', ct1, 'Propose a 30-minute slot', { notes: 'Meeting room 2', date: pk });
  await act('candidate', ct1, 'Respond to a slot', { decision: 'available', slot: 1 });
  await act('panel', ct1, 'Respond to a slot', { decision: 'available', slot: 1 });
  await act('hr', ct1, 'Confirm and send schedule', { slot: 1 });
  await act('panel', ct1, 'Submit panel feedback', { decision: 'recommend',
    notes: 'Attended and answered all questions.', criteria: { 'Scenario explanation': 'Correct and clear.' } });
  await suffix(ct1);
  console.log('PASS Angular browser CT1 with availability, confirmed schedule, feedback and closure');
} finally {
  await browser.close();
}







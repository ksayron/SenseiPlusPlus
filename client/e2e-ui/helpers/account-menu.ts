import type { Page } from '@playwright/test'

export async function selectInterfaceLanguage(page: Page, language: 'ru' | 'en') {
  const picker = page.locator('.language-picker select')
  if (await picker.isVisible()) {
    await picker.selectOption(language)
    return
  }
  const trigger = page.locator('.account-menu-trigger')
  if (await trigger.getAttribute('aria-expanded') !== 'true') await trigger.click()
  await page.getByRole('dialog').getByRole('button', { name: language.toUpperCase(), exact: true }).click()
  await page.keyboard.press('Escape')
}

export async function toggleNightAppearance(page: Page) {
  await page.locator('.account-menu-trigger').click()
  await page.locator('.account-menu-popup').getByRole('switch', { name: /Dark theme|Тёмная тема/ }).click()
  await page.keyboard.press('Escape')
}

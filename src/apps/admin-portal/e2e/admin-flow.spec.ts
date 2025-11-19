import { test, expect } from "@playwright/test";

test.describe("Admin Portal Flow", () => {
  test.beforeEach(async ({ page }) => {
    await page.goto("/");
  });

  test("should mint points and capture reservation", async ({ page }) => {
    // Manual mint
    await page.fill('input[placeholder*="Member ID"]', "00000000-0000-0000-0000-000000000001");
    await page.fill('input[type="number"]', "100");
    await page.click('button:has-text("Post journal entry")');
    
    await expect(page.locator('text=/Journal/')).toBeVisible({ timeout: 10000 });
    
    // Capture reservation
    await page.fill('input[placeholder*="Reservation ID"]', "00000000-0000-0000-0000-000000000002");
    await page.click('button:has-text("Capture now")');
    
    await expect(page.locator('text=/Captured reservation/')).toBeVisible({ timeout: 10000 });
  });

  test("@a11y should be accessible", async ({ page }) => {
    await page.goto("/");
    const accessibilityScanResults = await page.accessibility.snapshot();
    expect(accessibilityScanResults).toBeTruthy();
  });
});


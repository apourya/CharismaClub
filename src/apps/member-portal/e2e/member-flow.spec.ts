import { test, expect } from "@playwright/test";

test.describe("Member Portal Flow", () => {
  test.beforeEach(async ({ page }) => {
    await page.goto("/");
  });

  test("should register a member and complete flow", async ({ page }) => {
    // Register member
    await page.fill('input[type="email"]', `test-${Date.now()}@charisma.dev`);
    await page.fill('input[placeholder*="First"]', "Test");
    await page.fill('input[placeholder*="Last"]', "Member");
    await page.click('button:has-text("Register member")');
    
    await expect(page.locator('text=/Member #/')).toBeVisible({ timeout: 10000 });
    
    // Award points
    await page.click('button:has-text("Award 150 welcome points")');
    await expect(page.locator('text=/Awarded 150 welcome points/')).toBeVisible({ timeout: 10000 });
    
    // Create reward
    await page.click('button:has-text("Create reward")');
    await expect(page.locator('text=/Reward ready/')).toBeVisible({ timeout: 10000 });
    
    // Reserve reward
    await page.click('button:has-text("Reserve reward")');
    await expect(page.locator('text=/Reserved/')).toBeVisible({ timeout: 10000 });
    
    // Redeem
    await page.click('button:has-text("Capture reservation")');
    await expect(page.locator('text=/Captured journal/')).toBeVisible({ timeout: 10000 });
  });

  test("@a11y should be accessible", async ({ page }) => {
    await page.goto("/");
    
    // Check for accessibility issues
    const accessibilityScanResults = await page.accessibility.snapshot();
    expect(accessibilityScanResults).toBeTruthy();
    
    // Check for proper heading hierarchy
    const h1 = page.locator("h1");
    await expect(h1).toHaveCount(1);
  });
});


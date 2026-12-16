import { test, expect } from "@playwright/test";

// Recorrido e2e por las pantallas migradas a React, encadenando los enganches entre maestros:
// Familias → Productos (hereda el IVA de la familia) → Tarifas (fija precio de ese artículo).
// Serial: cada paso usa lo creado en el anterior.
test.describe.configure({ mode: "serial" });

const SUF = Date.now().toString().slice(-6);
const FAMILIA = `E2E Bebidas ${SUF}`;
const ARTICULO = `E2E Agua ${SUF}`;
const TARIFA = `E2E Tarifa ${SUF}`;

test("Familias: alta de una familia con IVA", async ({ page }) => {
  await page.goto("/app/familias");
  await page.getByRole("button", { name: "Nueva familia" }).click();
  await page.fill("#f_nombre", FAMILIA);
  await page.fill("#f_codigo", `E2E${SUF}`);
  await page.selectOption("#f_iva", { index: 1 }); // primer IVA disponible
  await page.getByRole("button", { name: "Guardar" }).click();
  await expect(page.getByText(FAMILIA)).toBeVisible();
});

test("Productos: el artículo hereda el IVA de la familia elegida", async ({ page }) => {
  await page.goto("/app/productos");
  await page.getByRole("button", { name: "Nuevo artículo" }).click();
  await page.fill("#p_nombre", ARTICULO);
  await page.selectOption("#p_familia", { label: FAMILIA });
  // El enganche: al elegir la familia, el IVA se hereda (deja de estar vacío).
  await expect(page.locator("#p_iva")).not.toHaveValue("");
  await page.fill("#p_venta", "1.5");
  await page.getByRole("button", { name: "Guardar" }).click();
  await expect(page.getByText(ARTICULO)).toBeVisible();
});

test("Tarifas: crear tarifa y fijar el precio de ese artículo", async ({ page }) => {
  await page.goto("/app/tarifas");
  await page.getByRole("button", { name: "Nueva tarifa" }).click();
  await page.fill("#t_nombre", TARIFA);
  await page.getByRole("button", { name: "Guardar" }).click();

  await page.getByText(TARIFA).click();
  await expect(page.getByRole("button", { name: "Tarifas" })).toBeVisible(); // «← Tarifas»
  await page.getByRole("button", { name: "Añadir artículo" }).click();
  await page.selectOption("#l_producto", { label: ARTICULO });
  // El precio parte del catálogo del artículo (1,50).
  await expect(page.locator("#l_precio")).toHaveValue("1.5");
  await page.getByRole("button", { name: "Fijar precio" }).click();
  await expect(page.getByText(ARTICULO)).toBeVisible();
});

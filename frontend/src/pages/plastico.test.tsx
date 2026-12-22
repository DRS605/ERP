import { beforeEach, describe, expect, it, vi } from "vitest";
import { useState } from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

// El impuesto de los envases de plástico: la ficha del artículo y del cliente, lo que suma al facturar y la rectificativa.
const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { PlasticoArticulo } from "../components/PlasticoArticulo";
import { totalesLineas, type LineaVenta } from "../components/EditorLineasVenta";
import { cuerpoArticulo, formularioDe, pestanaArticulo, type FormularioArticulo } from "../lib/articulos";
import { ARTICULO } from "../lib/articulos.fixture";
import { cuotaPlastico, kgRepercutidos, regimenesDe } from "../lib/plastico";
import type { PrecioResuelto } from "../lib/tarifas";
import type { Cliente } from "../lib/tipos";
import { Facturas } from "./Facturas";
import { FichaCliente } from "./FichaCliente";
import { Presupuestos } from "./Presupuestos";

const normal = (s: string | null | undefined) => (s ?? "").replace(/\s+/g, " ").trim();
const precio = (kgPlastico: number | null): PrecioResuelto => ({
  productoId: "p1", precio: 0.3, precioSinDescuento: 0.3, descuentoPorcentaje: 0, precioConIva: 0.363, origen: "Catalogo", tarifaId: null, tarifaNombre: null, ambito: null,
  cantidadDesde: 0, hasta: null, permiteCambiar: true, faltaCambio: null, sobre: null, kgPlastico,
});
const linea = (c: Partial<LineaVenta> = {}): LineaVenta => ({ productoId: "p1", descripcion: "Bandeja", cantidad: 1000, precioUnitario: 0.3, descuento: 0, codigoIva: "IVA21", tarifa: precio(0.02), ...c });
const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }];
const MENCION = "Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): en la factura se añaden 9,00 € por 20 kg de plástico no reciclado.";
const FACTURA = {
  id: "f1", numeroCompleto: "FA2026/000001", clienteId: "c1", clienteNombre: "ACME SL", clienteNif: "B1", fechaEmision: "2026-12-01", estado: "Emitida", total: 373.89, baseImponible: 309, cuotaIva: 64.89,
  retencionIrpf: 0, recargoTotal: 0, porcentajeIrpf: 0, tipo: "Ordinaria", mencionPlastico: "Impuesto especial (Ley 7/2022): 1 kg exentos.", lineas: [
    { productoId: "p1", descripcion: "Bandeja", cantidad: 1000, precioUnitario: 0.3, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 300, esImpuestoPlastico: false,
      plastico: [{ articulo: "Bandeja", clave: "Envase", kg: 0.025, kgNoReciclado: 0.02, regimen: "Sujeto", fabricado: true }] },
    { productoId: null, descripcion: "Impuesto (kg)", cantidad: 20, precioUnitario: 0.45, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 9, esImpuestoPlastico: true, plastico: null },
  ],
};
let datos: Record<string, unknown>;

beforeEach(() => {
  for (const f of [get, post, put, del]) f.mockReset();
  datos = {
    "/clientes": [{ id: "c1", nombre: "ACME SL" }], "/productos": [{ id: "p1", nombre: "Bandeja", referencia: "BAN", precioUnitario: 0.3, codigoIva: "IVA21" }], "/impuestos": IMPUESTOS,
    "/facturas": [FACTURA], "/facturas/f1": FACTURA, "/presupuestos": [{ id: "q1", numeroCompleto: "PR-1", clienteNombre: "ACME SL", fecha: "2026-12-01", validez: "2026-12-31", total: 363, estado: "Emitido" }],
    "/presupuestos/q1": { id: "q1", numeroCompleto: "PR-1", clienteId: "c1", clienteNombre: "ACME SL", fecha: "2026-12-01", validez: "2026-12-31", estado: "Emitido", baseImponible: 300, cuotaIva: 63, total: 363,
      facturaId: null, lineas: [FACTURA.lineas[0]], mencionPlastico: MENCION },
  };
  get.mockImplementation((ruta: string) => Promise.resolve(datos[ruta] ?? []));
  post.mockImplementation((ruta: string, cuerpo: { lineas?: unknown[] }) => Promise.resolve(ruta === "/precios-venta" ? cuerpo.lineas!.map(() => precio(0.02)) : { id: "x" }));
  put.mockResolvedValue({ id: "x" });
});

describe("El plástico en la ficha del artículo", () => {
  function Bloque({ de, onForm }: { de: FormularioArticulo; onForm: (f: FormularioArticulo) => void }) {
    const [form, setForm] = useState(de);
    onForm(form);
    return <PlasticoArticulo form={form} onForm={setForm} />;
  }

  it("se rellena, dice lo que supone y se guarda", () => {
    let form = formularioDe(ARTICULO);
    expect(cuerpoArticulo(form).plastico).toBeNull();
    render(<Bloque de={form} onForm={(f) => { form = f; }} />);
    expect(screen.queryByLabelText("Cómo tributa")).toBeNull();

    fireEvent.change(screen.getByLabelText("Plástico no reutilizable"), { target: { value: "Cierre" } });
    fireEvent.change(screen.getByLabelText("Kilos por ud"), { target: { value: "0,025" } });
    fireEvent.change(screen.getByLabelText("Reciclados (kg)"), { target: { value: "0,005" } });
    fireEvent.change(screen.getByLabelText("Certificado del plástico reciclado"), { target: { value: " AENOR A-1 " } });
    expect(normal(screen.getAllByRole("note").pop()?.textContent)).toBe("Ya va en su precio de compra: 0,009 € por ud. Se le dice al cliente que lo pida en su ficha.");
    fireEvent.click(screen.getByLabelText("El envase lo fabricamos nosotros"));
    expect(normal(screen.getAllByRole("note").pop()?.textContent)).toBe("Al facturar se añaden 0,009 € por ud: 0,02 kg a 0,45 €.");
    fireEvent.change(screen.getByLabelText("Cómo tributa"), { target: { value: "OtroDestino" } });
    expect(cuerpoArticulo(form).plastico).toEqual({ clave: "Cierre", kg: 0.025, kgReciclado: 0.005, regimen: "OtroDestino", certificado: "AENOR A-1", fabricado: true });

    // Un envase no puede ir exento por usarse en otra cosa.
    fireEvent.change(screen.getByLabelText("Plástico no reutilizable"), { target: { value: "Envase" } });
    expect(cuerpoArticulo(form).plastico?.regimen).toBe("Sujeto");
    expect(cuerpoArticulo({ ...form, clase: "Servicio" }).plastico).toBeNull();
  });

  it("vuelve igual de lo guardado, y sus errores salen en su pestaña", () => {
    const plastico = { clave: "Envase" as const, kg: 0.0125, kgReciclado: 0, regimen: "Sanitario" as const, certificado: null, fabricado: false };
    expect(cuerpoArticulo(formularioDe({ ...ARTICULO, plastico })).plastico).toEqual(plastico);
    expect(pestanaArticulo("Indica los kilos de plástico que lleva una unidad del artículo.")).toBe("unidades");
    expect(regimenesDe("Envase").map((r) => r.valor)).not.toContain("OtroDestino");
  });
});

describe("El impuesto en los documentos de venta", () => {
  it("la factura lo suma por cada IVA; el presupuesto solo lo avisa", () => {
    const lineas = [linea(), linea({ cantidad: 10, precioUnitario: 2, codigoIva: "IVA10", tarifa: precio(0.5) }), linea({ tarifa: precio(null), cantidad: 1, precioUnitario: 5 })];
    const t = totalesLineas(lineas, IMPUESTOS);
    expect([t.base, t.plastico.cuota, t.plastico.kg].map((n) => Number(n.toFixed(4)))).toEqual([336.25, 11.25, 25]);
    // 21 % de 300, 5 y 9 €; 10 % de 20 y 2,25 € (0,225 son 0,23).
    expect(t.iva).toBe(68.17);
    expect(totalesLineas(lineas, IMPUESTOS, null, undefined, true)).toMatchObject({ base: 325, plastico: { cuota: 11.25 } });
    // El recargo de equivalencia también grava el impuesto de lo que lo lleva.
    expect(totalesLineas([linea()], IMPUESTOS, null, [{ id: "p1", nombre: "Bandeja", referencia: null, precioUnitario: 1, codigoIva: "IVA21", tipo: "Bien" }]).rec).toBe(16.07);
  });

  it("la cuota se calcula con los kilos a tres decimales", () => {
    expect(cuotaPlastico(0.0334)).toBe(0.01);
    expect(cuotaPlastico(1.1)).toBe(0.5);
    expect(kgRepercutidos([{ articulo: "", clave: "Envase", kg: 1, kgNoReciclado: 1, regimen: "Sanitario", fabricado: true }, { articulo: "", clave: "Envase", kg: 1, kgNoReciclado: 0.4, regimen: "Sujeto", fabricado: true }])).toBe(0.4);
  });

  it.each([
    ["factura", Facturas, "+ Nueva factura", "La base incluye 0,01 € del impuesto de los envases de plástico, por 0,02 kg.", "0,37 €"],
    ["presupuesto", Presupuestos, "+ Nuevo presupuesto", "En la factura se añaden 0,01 € del impuesto de los envases de plástico, por 0,02 kg.", "0,36 €"],
  ] as const)("%s nueva: se ve antes de guardar", async (_, Pantalla, boton, nota, total) => {
    render(<ProveedorToast><Pantalla /></ProveedorToast>);
    fireEvent.click(await screen.findByRole("button", { name: boton }));
    await screen.findByRole("option", { name: /BAN · Bandeja/ });
    fireEvent.change(screen.getByLabelText("Artículo de la línea 1"), { target: { value: "p1" } });
    await waitFor(() => expect(screen.getAllByRole("note").map((n) => normal(n.textContent))).toContain(nota));
    expect(screen.getAllByText((t) => normal(t) === total).length).toBeGreaterThan(0);
  });

  it("al rectificar no va la línea del impuesto: se calcula con lo que queda", async () => {
    render(<ProveedorToast><Facturas /></ProveedorToast>);
    fireEvent.click(await screen.findByText("FA2026/000001"));
    expect(await screen.findByText("Impuesto especial (Ley 7/2022): 1 kg exentos.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Rectificar…" }));
    fireEvent.change(await screen.findByLabelText("Cant."), { target: { value: "500" } });
    // 500 × 0,30 = 150 €, y 10 kg de plástico: 4,50 €. Con su IVA, 186,95 €.
    expect(await screen.findByText((t) => normal(t) === "186,95 €")).toBeInTheDocument();
    expect(normal(screen.getByRole("note").textContent)).toBe("Con 4,50 € del impuesto de los envases de plástico, que se calcula con lo que queda.");
    fireEvent.change(screen.getByLabelText("Motivo de la rectificación"), { target: { value: "Devolución" } });
    fireEvent.click(screen.getByRole("button", { name: "Emitir rectificativa" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/rectificar", expect.objectContaining({ lineas: [expect.objectContaining({ productoId: "p1", cantidad: 500 })] })));
  });

  it("el presupuesto guardado dice lo que se añadirá en la factura", async () => {
    render(<ProveedorToast><Presupuestos /></ProveedorToast>);
    fireEvent.click(await screen.findByText("PR-1"));
    expect(await screen.findByText(MENCION)).toBeInTheDocument();
  });
});

describe("El cliente en el impuesto del plástico", () => {
  const CLIENTE = { id: "c1", codigo: "1", nombre: "Laboratorio SL", pais: "ES", activo: true, sujetoId: "s1", regimenIva: "General", portes: "NoAplica", informarPlastico: true } as unknown as Cliente;

  it("lo exento lleva la fecha de su declaración, y sin exención se quita", async () => {
    render(<ProveedorToast><FichaCliente cliente={CLIENTE} onCerrar={() => undefined} onGuardado={() => undefined} onCambio={() => undefined} /></ProveedorToast>);
    fireEvent.click(await screen.findByRole("tab", { name: /Fiscal/ }));
    expect((screen.getByLabelText(/^Pide que la factura diga/) as HTMLInputElement).checked).toBe(true);
    expect(screen.queryByLabelText(/^Fecha de su declaración previa/)).toBeNull();
    fireEvent.change(screen.getByLabelText("Exención de lo que nos compra"), { target: { value: "Sanitario" } });
    fireEvent.change(screen.getByLabelText(/^Fecha de su declaración previa/), { target: { value: "2026-03-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1", expect.objectContaining({ informarPlastico: true, exencionPlastico: "Sanitario", declaracionPlastico: "2026-03-01" })));
  });
});

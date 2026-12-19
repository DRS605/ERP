import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Facturas } from "./Facturas";

const FACTURAS = [
  { id: "f1", numeroCompleto: "FA2026/000001", clienteNombre: "ACME SL", clienteNif: "B1", fechaEmision: "2026-12-01", estado: "Emitida", total: 121, baseImponible: 100, cuotaIva: 21, retencionIrpf: 0, tipo: "Completa" },
];
const CLIENTES = [{ id: "c1", nombre: "ACME SL" }];
const PRODUCTOS = [{ id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 10, codigoIva: "IVA21" }];
const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 }];

function respuesta(ruta: string) {
  if (ruta === "/facturas") return Promise.resolve(FACTURAS);
  if (ruta === "/clientes") return Promise.resolve(CLIENTES);
  if (ruta === "/productos") return Promise.resolve(PRODUCTOS);
  if (ruta === "/impuestos") return Promise.resolve(IMPUESTOS);
  return Promise.resolve([]);
}

function montar() {
  return render(
    <ProveedorToast>
      <Facturas />
    </ProveedorToast>,
  );
}

describe("Facturas (alta enganchada con Artículos)", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    get.mockImplementation(respuesta);
  });

  it("lista las facturas", async () => {
    montar();
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.getByText("ACME SL")).toBeInTheDocument();
  });

  it("al elegir un artículo rellena la línea y calcula los totales en vivo", async () => {
    montar();
    await screen.findByText("FA2026/000001");
    fireEvent.click(screen.getByText("+ Nueva factura"));
    // El selector de artículo de la primera línea.
    const selArticulo = await screen.findByRole("combobox", { name: "" }).catch(() => null);
    void selArticulo;
    const combos = screen.getAllByRole("combobox");
    // El combo de artículo contiene la opción "Agua 1L".
    const comboArticulo = combos.find((c) => c.querySelector('option[value="p1"]'))!;
    fireEvent.change(comboArticulo, { target: { value: "p1" } });
    // Descripción rellenada.
    expect((screen.getByDisplayValue("Agua 1L") as HTMLInputElement)).toBeInTheDocument();
    // Totales: 1 x 10 = 10 base, 21% IVA = 2,10 → total 12,10.
    await waitFor(() => expect(screen.getByText("12,10 €")).toBeInTheDocument());
  });
});

describe("Facturas (detalle con el contenido legal)", () => {
  const RECTIFICATIVA = {
    ...FACTURAS[0],
    id: "f1",
    numeroCompleto: "R2026/000001",
    tipo: "Rectificativa",
    fechaOperacion: "2026-11-28",
    clienteCalle: "Avda. del Mediterráneo 12",
    clienteCodigoPostal: "04700",
    clientePoblacion: "El Ejido",
    clienteProvincia: "Almería",
    clientePais: "ES",
    porcentajeIrpf: 0,
    recargoTotal: 5.2,
    motivoRectificacion: "Descuento no aplicado",
    rectificaNumero: "FA2026/000007",
    rectificaFecha: "2026-11-20",
    lineas: [
      { descripcion: "Tomate", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 10, porcentajeIva: 21, base: 90 },
    ],
  };

  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => (ruta === "/facturas/f1" ? Promise.resolve(RECTIFICATIVA) : respuesta(ruta)));
  });

  it("muestra el domicilio, la factura rectificada, el motivo, el descuento y el recargo", async () => {
    montar();
    fireEvent.click(await screen.findByText("FA2026/000001"));

    expect(await screen.findByText("Factura rectificativa R2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Avda. del Mediterráneo 12")).toBeInTheDocument();
    expect(screen.getByText("04700 El Ejido (Almería)")).toBeInTheDocument();
    expect(screen.getByText(/Rectifica a la factura FA2026\/000007 de/)).toBeInTheDocument();
    expect(screen.getByText("Motivo: Descuento no aplicado")).toBeInTheDocument();
    expect(screen.getByText(/Operación:/)).toBeInTheDocument();
    expect(screen.getByText("Dto.")).toBeInTheDocument();
    expect(screen.getByText("10%")).toBeInTheDocument();
    expect(screen.getByText("Recargo de equivalencia")).toBeInTheDocument();
  });
});

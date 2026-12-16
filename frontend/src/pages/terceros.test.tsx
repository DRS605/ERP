import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Proveedores } from "./Proveedores";
import { Comerciales } from "./Comerciales";
import { Transportistas } from "./Transportistas";
import { ZonasReparto } from "./ZonasReparto";
import { TiposTercero } from "./TiposTercero";

const DATOS: Record<string, unknown[]> = {
  "/proveedores": [{ id: "1", nombre: "Suministros SL", codigo: "P001", nifFiscal: "B12345678", email: null, poblacion: "Elche", provincia: "Alicante", porcentajeIrpfDefecto: 0, activo: true, esAcreedor: false }],
  "/comerciales": [{ id: "1", nombre: "Marta Ruiz", email: "marta@x.es", comisionPorcentaje: 5, activo: true }],
  "/transportistas": [{ id: "1", nombre: "Seur", codigo: "T1", nifFiscal: null, telefono: "900000000", email: null, activo: true }],
  "/zonas-reparto": [{ id: "1", nombre: "Centro", codigo: "Z1", diaReparto: 2, orden: 1, activa: true }],
  "/tipos-tercero": [{ id: "1", nombre: "Mayorista", ambito: "Cliente", activo: true }],
};

function montar(Componente: () => React.JSX.Element) {
  return render(
    <ProveedorToast>
      <Componente />
    </ProveedorToast>,
  );
}

describe("Maestros de terceros (migración)", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => Promise.resolve(DATOS[ruta] ?? []));
  });

  it("Proveedores lista sus filas", async () => {
    montar(Proveedores);
    expect(await screen.findByText("Suministros SL")).toBeInTheDocument();
  });
  it("Comerciales lista sus filas", async () => {
    montar(Comerciales);
    expect(await screen.findByText("Marta Ruiz")).toBeInTheDocument();
  });
  it("Transportistas lista sus filas", async () => {
    montar(Transportistas);
    expect(await screen.findByText("Seur")).toBeInTheDocument();
  });
  it("Zonas de reparto lista sus filas", async () => {
    montar(ZonasReparto);
    expect(await screen.findByText("Centro")).toBeInTheDocument();
    expect(screen.getByText("Martes")).toBeInTheDocument();
  });
  it("Tipos de tercero lista sus filas", async () => {
    montar(TiposTercero);
    expect(await screen.findByText("Mayorista")).toBeInTheDocument();
    expect(screen.getByText("Solo clientes")).toBeInTheDocument();
  });
});

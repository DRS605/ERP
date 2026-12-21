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
  "/transportistas": [{
    id: "1", nombre: "Seur", codigo: "T1", nifFiscal: null, tipo: "Agencia", telefono: "900000000", email: null, activo: true, proveedor: null,
    vehiculos: [], conductores: [], rutas: 1, clientes: 0, proveedores: 0,
  }],
  "/zonas-reparto": [{
    id: "1", nombre: "Centro", codigo: "Z1", diasReparto: [2, 4], diasTexto: "martes y jueves", orden: 1, transportistaId: "1", transportista: "Seur",
    observaciones: null, activa: true, proximoReparto: "2026-12-22", clientes: 3, direcciones: 1,
  }],
  "/tipos-tercero": [{ id: "1", codigo: "MAY", nombre: "Mayorista", ambito: "Cliente", activo: true, observaciones: null, clientes: 4, proveedores: 0 }],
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
    expect(screen.getByText("M · J")).toBeInTheDocument();
    expect(screen.getByText("martes 22/12/2026")).toBeInTheDocument();
  });
  it("Tipos de tercero lista sus filas", async () => {
    montar(TiposTercero);
    expect(await screen.findByText("Mayorista")).toBeInTheDocument();
    expect(screen.getByText("Solo clientes")).toBeInTheDocument();
  });
});

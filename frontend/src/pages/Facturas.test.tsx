import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Facturas } from "./Facturas";

const FACTURAS = [
  {
    id: "f1", numeroCompleto: "FA2026/000001", clienteNombre: "ACME SL", clienteNif: "B1", fechaEmision: "2026-12-01", estado: "Emitida", total: 121, baseImponible: 100, cuotaIva: 21, retencionIrpf: 0, tipo: "Ordinaria",
    situacion: "PorCobrar", cobrado: 0, pendiente: 121, proximoVencimiento: "2026-12-31", pedidos: [], albaranes: [],
  },
];

function respuesta(ruta: string) {
  if (ruta.startsWith("/facturas/lista")) return Promise.resolve({ facturas: FACTURAS, hayMas: false });
  return Promise.resolve([]);
}

function montar() {
  return render(
    <ProveedorToast>
      <Facturas />
    </ProveedorToast>,
  );
}

describe("Facturas", () => {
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

  it("dice en qué trimestre va su IVA si no es el de su fecha", async () => {
    get.mockImplementation((ruta: string) => (ruta === "/facturas/f1"
      ? Promise.resolve({ ...RECTIFICATIVA, tipo: "Ordinaria", numeroCompleto: "FA2026/000001", fechaEmision: "2026-04-03", fechaOperacion: "2026-03-31", fechaDevengo: "2026-03-31" }) : respuesta(ruta)));
    montar();
    fireEvent.click(await screen.findByText("FA2026/000001"));
    expect(await screen.findByText("En el 1T de 2026")).toBeInTheDocument();
  });

  it("muestra el domicilio, la factura rectificada, el motivo, el descuento y el recargo", async () => {
    montar();
    fireEvent.click(await screen.findByText("FA2026/000001"));

    expect(await screen.findByRole("heading", { name: "Factura rectificativa R2026/000001" })).toBeInTheDocument();
    expect(screen.getByText("Avda. del Mediterráneo 12")).toBeInTheDocument();
    expect(screen.getByText("04700 El Ejido (Almería)")).toBeInTheDocument();
    expect(screen.getByText(/Rectifica a la factura/)).toHaveTextContent("Rectifica a la factura FA2026/000007 del 20/11/2026. Motivo: Descuento no aplicado");
    expect(screen.getByText("Operación").nextSibling).toHaveTextContent("28/11/2026");
    expect(screen.queryByText(/Va en el/)).toBeNull();
    expect(screen.getByRole("columnheader", { name: "Dto. %" })).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "Líneas a facturar" })).getAllByRole("cell").map((c) => c.textContent)).toContain("10");
    expect(screen.getByText("Recargo de equivalencia")).toBeInTheDocument();
  });
});

describe("Facturas: la lista ordena, filtra y suma lo que se ve (UI-1c)", () => {
  const VARIAS = [
    ...FACTURAS,
    { ...FACTURAS[0], id: "f2", numeroCompleto: "FA2026/000002", clienteNombre: "Bodegas Sur", fechaEmision: "2026-11-15", situacion: "Cobrada", total: 1210.5, cobrado: 1210.5, pendiente: 0, proximoVencimiento: null },
    { ...FACTURAS[0], id: "f3", numeroCompleto: "FA2026/000003", clienteNombre: "Agrícola Norte", fechaEmision: "2026-12-10", total: 60, pendiente: 60 },
    { ...FACTURAS[0], id: "f4", numeroCompleto: "FA2026/000004", clienteNombre: "Anulada SL", fechaEmision: "2026-12-11", situacion: "Anulada", total: 5000, pendiente: 0, proximoVencimiento: null },
  ];
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => (ruta.startsWith("/facturas/lista") ? Promise.resolve({ facturas: VARIAS, hayMas: false }) : respuesta(ruta)));
  });

  it("suma el total de las facturas que quedan tras filtrar por estado y por fecha", async () => {
    montar();
    await screen.findByText("FA2026/000003");
    expect(screen.getByText("4 facturas")).toBeInTheDocument();
    // Lo anulado se ve, pero no suma.
    expect(screen.getByText("1.391,50 €")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Estado"), { target: { value: "Pendiente de cobro" } });
    expect(screen.getByText("2 de 4 facturas")).toBeInTheDocument();
    // En el total y en lo pendiente.
    expect(screen.getAllByText("181,00 €")).toHaveLength(2);
    expect(screen.queryByText("Bodegas Sur")).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Filtrar Emisión"), { target: { value: ">= 05/12/2026" } });
    expect(screen.getByText("1 de 4 facturas")).toBeInTheDocument();
    expect(screen.getByText("Agrícola Norte")).toBeInTheDocument();
  });

  it("se entra a una factura por su dirección, y sus líneas dicen con qué albarán se entregaron", async () => {
    const linea = (descripcion: string, mas: object) => ({ descripcion, cantidad: 1, precioUnitario: 10, porcentajeIva: 10, porcentajeDescuento: 0, base: 10, cuotaIva: 1, ...mas });
    const a1 = { albaranId: "a1", albaranNumero: "ALB2026/000001", albaranFecha: "2026-12-01" };
    const detalle = { ...FACTURAS[0], lineas: [linea("Agua", a1), linea("Zumo", a1), linea("Papel", { albaranId: "a2", albaranNumero: "ALB2026/000002", albaranFecha: "2026-12-08" }), linea("Portes", {})], pendiente: 121, cobros: [] };
    get.mockImplementation((r: string) => (r === "/facturas/f1" ? Promise.resolve(detalle) : respuesta(r)));
    const router = createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }, { path: "/albaranes/:id", element: <p>el albarán</p> }], { initialEntries: ["/facturas/f1"] });
    render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
    expect(await screen.findByText("ALB2026/000001")).toBeInTheDocument();
    // Uno por albarán, no por línea.
    expect(screen.getAllByText(/^Albarán/)).toHaveLength(2);
    expect(screen.getByText("ALB2026/000002").closest("td")).toHaveTextContent("Albarán ALB2026/000002 del 08/12/2026");
    fireEvent.click(screen.getByText("ALB2026/000002"));
    expect(await screen.findByText("el albarán")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/albaranes/a2");
  });
});

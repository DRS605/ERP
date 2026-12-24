import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Facturas } from "./Facturas";

// B0-8: desde la ficha de la factura se ven y se deshacen los cobros, se anula y se rectifica con todas
// las líneas (y su artículo).
const RESUMEN = [
  {
    id: "f1", numeroCompleto: "FA2026-7", clienteNombre: "Cliente SL", clienteNif: "B12345674", fechaEmision: "2026-12-01", estado: "Emitida", tipo: "Ordinaria", total: 363, baseImponible: 300, cuotaIva: 63, retencionIrpf: 0,
    situacion: "PorCobrar", cobrado: 50, pendiente: 313, proximoVencimiento: "2026-12-31",
  },
];
const DETALLE = {
  ...RESUMEN[0],
  fechaOperacion: "2026-12-01",
  clienteCalle: "",
  clienteCodigoPostal: "",
  clientePoblacion: "",
  clienteProvincia: "",
  clientePais: "ES",
  porcentajeIrpf: 0,
  recargoTotal: 0,
  lineas: [
    { productoId: "p1", descripcion: "Saco de pienso", cantidad: 10, precioUnitario: 20, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 200 },
    { productoId: null, descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 100 },
  ],
};
const plazo = (pendiente: number) => ({ numero: 1, fecha: "2026-12-31", importe: 363, pendiente, vencido: false, remesaId: null, remesaNumero: null, remesaCobrada: false });
const COBRADA_EN_PARTE = {
  total: 363, cobrado: 50, pendiente: 313, situacion: "PorCobrar", vencimientos: [plazo(313)], cobros: [{ id: "m1", fecha: "2026-12-05", importe: 50, metodo: "Transferencia", remesaNumero: null }] as object[],
};
let cobro = COBRADA_EN_PARTE;

function respuesta(ruta: string) {
  if (ruta.startsWith("/facturas/lista")) return Promise.resolve({ facturas: RESUMEN, hayMas: false });
  if (ruta === "/facturas/f1") return Promise.resolve(DETALLE);
  if (ruta === "/facturas/f1/cobro") return Promise.resolve(cobro);
  if (ruta === "/impuestos") return Promise.resolve([{ codigo: "IVA21", nombre: "General", porcentaje: 21 }, { codigo: "IVA10", nombre: "Reducido", porcentaje: 10 }]);
  return Promise.resolve([]);
}

async function abrirDetalle() {
  render(<ProveedorToast><Facturas /></ProveedorToast>);
  fireEvent.click(await screen.findByText("FA2026-7"));
  await screen.findByRole("heading", { name: "Factura FA2026-7" });
}

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  del.mockReset();
  cobro = COBRADA_EN_PARTE;
  get.mockImplementation(respuesta);
  post.mockResolvedValue({});
  del.mockResolvedValue(undefined);
});

describe("Ficha de factura: cobros, anulación y rectificativa", () => {
  it("lista los cobros con el pendiente y deshace uno", async () => {
    await abrirDetalle();
    expect(screen.getByText("Cobrada en parte")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Vencimientos y cobros" }));
    const tabla = await screen.findByRole("table", { name: "Cobros de la factura" });
    expect(tabla).toHaveTextContent("Transferencia");
    expect(screen.getByText(/Pendiente:/)).toHaveTextContent("313");

    cobro = { ...COBRADA_EN_PARTE, cobrado: 0, pendiente: 363, vencimientos: [plazo(363)], cobros: [] };
    fireEvent.click(screen.getByText("Deshacer"));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Deshacer" }));

    await waitFor(() => expect(del).toHaveBeenCalledWith("/tesoreria/movimientos/m1"));
    expect(await screen.findByText("Sin cobros registrados.")).toBeInTheDocument();
    expect(screen.queryByText("Cobrada en parte")).toBeNull();
  });

  it("anula con el motivo indicado", async () => {
    await abrirDetalle();
    fireEvent.click(screen.getByText("Anular…"));
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "Duplicada" } });
    fireEvent.click(screen.getByText("Anular factura"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas/f1/anular", { motivo: "Duplicada" }));
  });

  it("no anula sin motivo", async () => {
    await abrirDetalle();
    fireEvent.click(screen.getByText("Anular…"));
    fireEvent.click(screen.getByText("Anular factura"));
    await waitFor(() => expect(screen.getByRole("dialog")).toBeInTheDocument());
    expect(post).not.toHaveBeenCalled();
  });

  it("rectifica partiendo de todas las líneas y conserva el artículo de cada una", async () => {
    await abrirDetalle();
    fireEvent.click(screen.getByText("Rectificar…"));
    await screen.findByRole("dialog", { name: "Rectificar FA2026-7" });
    expect((screen.getByLabelText("Descripción", { selector: "#rc_desc_1" }) as HTMLInputElement).value).toBe("Portes");

    fireEvent.change(screen.getByLabelText("Por qué se rectifica"), { target: { value: "CambioDePrecio" } });
    expect(screen.getByLabelText("Clave para Hacienda")).toHaveValue("R1");
    fireEvent.change(screen.getByLabelText("Explicación, si hace falta"), { target: { value: "Precio pactado" } });
    fireEvent.change(document.getElementById("rc_prec_0")!, { target: { value: "18" } });
    fireEvent.click(screen.getByText("Emitir rectificativa"));

    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][0]).toBe("/facturas/f1/rectificar");
    expect(post.mock.calls[0][1]).toEqual({
      causa: "CambioDePrecio", tipo: null, motivo: "Precio pactado",
      lineas: [
        { productoId: "p1", descripcion: "Saco de pienso", cantidad: 10, precioUnitario: 18, porcentajeDescuento: 0, codigoIva: "IVA21" },
        { productoId: null, descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, codigoIva: "IVA21" },
      ],
    });
  });

  it("una rectificativa no se anula: se corrige con otra", async () => {
    get.mockImplementation((ruta: string) =>
      ruta === "/facturas/f1" ? Promise.resolve({ ...DETALLE, tipo: "Rectificativa" }) : respuesta(ruta));
    render(<ProveedorToast><Facturas /></ProveedorToast>);
    fireEvent.click(await screen.findByText("FA2026-7"));
    await screen.findByRole("heading", { name: "Factura rectificativa FA2026-7" });
    expect(screen.queryByText("Anular…")).toBeNull();
    expect(screen.getByText("Rectificar…")).toBeInTheDocument();
  });
});

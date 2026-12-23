import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Clientes } from "./Clientes";
import { facturaDePrueba } from "../lib/facturas.fixture";
import { Facturas } from "./Facturas";

// B0-7: el recargo de equivalencia sale de la ficha del cliente.
const CLIENTES = [
  { id: "c1", nombre: "Droguería Minorista", poblacion: "", provincia: "", activo: true, porcentajeIrpfDefecto: 0, recargoEquivalencia: true },
  { id: "c2", nombre: "Empresa General SL", poblacion: "", provincia: "", activo: true, porcentajeIrpfDefecto: 0, recargoEquivalencia: false },
];
const PRODUCTOS = [
  { id: "p1", nombre: "Detergente", referencia: null, precioUnitario: 100, codigoIva: "IVA21", tipo: "Bien" },
  { id: "p2", nombre: "Reparto", referencia: null, precioUnitario: 100, codigoIva: "IVA21", tipo: "Servicio" },
  { id: "p3", nombre: "Maquinaria", referencia: null, precioUnitario: 100, codigoIva: "IVA21", tipo: "Bien", sinRecargo: true },
];
const IMPUESTOS = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0, recargoEquivalencia: 0 },
];

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve(CLIENTES);
  if (ruta === "/productos") return Promise.resolve(PRODUCTOS);
  if (ruta === "/impuestos") return Promise.resolve(IMPUESTOS);
  if (ruta === "/facturas/nuevo") return Promise.resolve(facturaDePrueba({ id: "nuevo" }));
  return Promise.resolve([]);
}

function montar(ui: JSX.Element) {
  return render(<ProveedorToast>{ui}</ProveedorToast>);
}

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "nuevo" });
  put.mockResolvedValue({});
});

describe("Ficha de cliente: recargo de equivalencia", () => {
  it("la lista marca a los clientes en recargo", async () => {
    montar(<Clientes />);
    await screen.findByText("Droguería Minorista");
    expect(screen.getByText("Recargo eq.")).toBeInTheDocument();
    expect(screen.getAllByText("Sí")).toHaveLength(1);
  });

  it("al editar muestra el recargo de la ficha y lo guarda", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Empresa General SL"));
    fireEvent.click(screen.getByRole("tab", { name: "Fiscal" }));
    const casilla = screen.getByLabelText("Recargo de equivalencia (comerciante minorista)") as HTMLInputElement;
    expect(casilla.checked).toBe(false);
    fireEvent.click(casilla);
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][0]).toBe("/clientes/c2");
    expect(put.mock.calls[0][1]).toMatchObject({ recargoEquivalencia: true });
  });

  it("un cliente en recargo aparece marcado al editarlo", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Droguería Minorista"));
    fireEvent.click(screen.getByRole("tab", { name: "Fiscal" }));
    expect((screen.getByLabelText("Recargo de equivalencia (comerciante minorista)") as HTMLInputElement).checked).toBe(true);
  });
});

describe("Nueva factura: recargo de equivalencia", () => {
  async function abrirFactura() {
    montar(<Facturas />);
    fireEvent.click(await screen.findByText("+ Nueva factura"));
    await waitFor(() => expect(screen.getByRole("option", { name: "Droguería Minorista" })).toBeInTheDocument());
  }

  function elegirArticulo(id: string) {
    const combo = screen.getAllByRole("combobox").find((c) => c.querySelector(`option[value="${id}"]`))!;
    fireEvent.change(combo, { target: { value: id } });
  }

  it("con un cliente en recargo la casilla queda marcada y fija, y el total lo suma", async () => {
    await abrirFactura();
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "c1" } });
    const casilla = screen.getByLabelText("Recargo de equivalencia (cliente minorista)") as HTMLInputElement;
    expect(casilla.checked).toBe(true);
    expect(casilla.disabled).toBe(true);

    elegirArticulo("p1");
    // 100 + 21 IVA + 5,20 recargo.
    await waitFor(() => expect(screen.getByText("126,20 €")).toBeInTheDocument());
    expect(screen.getByText("5,20 €")).toBeInTheDocument();

    fireEvent.click(screen.getByText("Emitir factura"));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][1]).toMatchObject({ clienteId: "c1", recargoEquivalencia: true });
  });

  it("un artículo marcado sin recargo en su ficha no lo suma", async () => {
    await abrirFactura();
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "c1" } });
    elegirArticulo("p3");
    await waitFor(() => expect(screen.getByText("121,00 €")).toBeInTheDocument());
    expect(screen.queryByText("Recargo de equivalencia", { selector: "span" })).toBeNull();
  });

  it("un artículo de servicio no suma recargo", async () => {
    await abrirFactura();
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "c1" } });
    elegirArticulo("p2");
    await waitFor(() => expect(screen.getByText("121,00 €")).toBeInTheDocument());
    expect(screen.queryByText("Recargo de equivalencia", { selector: "span" })).toBeNull();
  });

  it("a un cliente sin recargo se le puede marcar a mano", async () => {
    await abrirFactura();
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "c2" } });
    const casilla = screen.getByLabelText("Recargo de equivalencia (cliente minorista)") as HTMLInputElement;
    expect(casilla.checked).toBe(false);
    expect(casilla.disabled).toBe(false);
    elegirArticulo("p1");
    await waitFor(() => expect(screen.getByText("121,00 €")).toBeInTheDocument());
    fireEvent.click(casilla);
    await waitFor(() => expect(screen.getByText("126,20 €")).toBeInTheDocument());
  });
});

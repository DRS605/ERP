// El diseño de los impresos de un cliente, de un proveedor o de una serie, que se guarda con su ficha.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";

const { get, put, permisos } = vi.hoisted(() => ({ get: vi.fn(), put: vi.fn(), permisos: { puede: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, put } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => permisos.puede } }));

import { CampoDisenoSerie, SeccionDisenos, useDisenosAsignados } from "./DisenosAsignados";

const diseno = (id: string, tipo: string, nombre: string) => ({ id, tipo, nombre, correcto: true, version: 1, cambiadoPor: null, actualizadoEn: "2026-12-25T08:00:00Z", asignaciones: [] });
const DISENOS = [diseno("d1", "Factura", "Con sello"), diseno("d2", "Factura", "Exportación"), diseno("d3", "AlbaranVenta", "Media página"), diseno("d4", "PedidoCompra", "Sin precios")];
const asignada = (tipo: string, disenoId: string | null, resto: object) => ({ id: `${tipo}${disenoId}`, tipo, ambito: "Cliente", serieId: null, clienteId: null, proveedorId: null, disenoId, ...resto });

function DeCliente({ id, de = "Cliente" }: { id: string | null; de?: "Cliente" | "Proveedor" }) {
  const estado = useDisenosAsignados(de, id);
  return <><SeccionDisenos estado={estado} prefijo="cli" /><button onClick={() => void estado.guardar(id ?? "nuevo")}>Guardar</button></>;
}
function DeSerie({ documento }: { documento: string }) {
  const estado = useDisenosAsignados("Serie", "s1");
  return <><CampoDisenoSerie estado={estado} documento={documento} id="dis" /><button onClick={() => void estado.guardar("s1")}>Guardar</button></>;
}

describe("diseños asignados", () => {
  let disenos: object[];
  let asignaciones: object[];
  beforeEach(() => {
    vi.clearAllMocks();
    permisos.puede = true;
    disenos = DISENOS;
    asignaciones = [];
    get.mockImplementation((r: string) => Promise.resolve(r.includes("asignaciones") ? asignaciones : disenos));
    put.mockResolvedValue(undefined);
  });

  it("el cliente elige solo entre los documentos con diseños propios y guarda lo que cambia", async () => {
    asignaciones = [asignada("Factura", "d1", { clienteId: "c1" }), asignada("AlbaranVenta", null, { clienteId: "c1" }), asignada("Factura", "d2", { ambito: "Empresa" })];
    render(<DeCliente id="c1" />);
    await waitFor(() => expect(screen.getByLabelText("Facturas")).toHaveValue("d1"));
    expect(screen.getByLabelText("Albaranes de venta")).toHaveValue("estandar");
    expect(screen.queryByLabelText("Presupuestos")).toBeNull();
    expect(screen.queryByLabelText("Pedidos de compra")).toBeNull();
    expect(get).toHaveBeenCalledWith("/disenos-impresos/asignaciones?clienteId=c1");

    fireEvent.change(screen.getByLabelText("Facturas"), { target: { value: "" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledTimes(1));
    expect(put).toHaveBeenCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: null, clienteId: "c1", proveedorId: null, disenoId: null, quitar: true });
    fireEvent.click(screen.getByText("Guardar"));
    await Promise.resolve();
    expect(put).toHaveBeenCalledTimes(1);
  });

  it("el proveedor elige el de sus pedidos de compra y ninguno de venta", async () => {
    asignaciones = [asignada("PedidoCompra", null, { ambito: "Proveedor", proveedorId: "p1" })];
    render(<DeCliente id="p1" de="Proveedor" />);
    await waitFor(() => expect(screen.getByLabelText("Pedidos de compra")).toHaveValue("estandar"));
    expect(screen.queryByLabelText("Facturas")).toBeNull();
    expect(get).toHaveBeenCalledWith("/disenos-impresos/asignaciones?proveedorId=p1");
    fireEvent.change(screen.getByLabelText("Pedidos de compra"), { target: { value: "d4" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/disenos-impresos/asignaciones", { tipo: "PedidoCompra", serieId: null, clienteId: null, proveedorId: "p1", disenoId: "d4", quitar: false }));
  });

  it("un cliente nuevo lo guarda con el identificador que recibe al darse de alta", async () => {
    render(<DeCliente id={null} />);
    fireEvent.change(await screen.findByLabelText("Facturas"), { target: { value: "d2" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: null, clienteId: "nuevo", proveedorId: null, disenoId: "d2", quitar: false }));
    expect(get).not.toHaveBeenCalledWith(expect.stringContaining("asignaciones"));
  });

  it("las series de rectificativas y tickets usan diseños de factura", async () => {
    render(<DeSerie documento="Rectificativa" />);
    fireEvent.change(await screen.findByLabelText("Diseño de impreso"), { target: { value: "estandar" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: "s1", clienteId: null, proveedorId: null, disenoId: null, quitar: false }));
  });

  it("sin diseños propios no aparece nada, y sin permiso solo se consulta", async () => {
    disenos = [];
    const { unmount } = render(<><DeCliente id="c1" /><DeSerie documento="Factura" /></>);
    await waitFor(() => expect(get).toHaveBeenCalledWith("/disenos-impresos"));
    await Promise.resolve();
    expect(screen.queryByRole("combobox")).toBeNull();
    unmount();

    disenos = DISENOS;
    permisos.puede = false;
    render(<DeSerie documento="Factura" />);
    expect(await screen.findByLabelText("Diseño de impreso")).toBeDisabled();
    fireEvent.click(screen.getByText("Guardar"));
    expect(put).not.toHaveBeenCalled();
  });
});

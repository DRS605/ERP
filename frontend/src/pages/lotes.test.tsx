// A7a en React: lotes y números de serie al recibir un pedido, en una entrada a mano y al terminar una orden, y la corrección de un lote.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Caducidades } from "./Caducidades";
import { PedidosCompra } from "./PedidosCompra";
import { Produccion } from "./Produccion";
import { Stock } from "./Stock";

const montar = (C: () => React.JSX.Element) => render(<ProveedorToast><C /></ProveedorToast>);
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const responder = (rutas: Record<string, unknown>) => get.mockImplementation((r: string) => Promise.resolve(rutas[r.split("?")[0]] ?? []));

describe("Lotes y caducidad en las pantallas", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    put.mockReset();
  });

  const linea = (id: string, descripcion: string, pendienteRecibir: number, mas = {}) => ({
    id, productoId: id, descripcion, cantidad: pendienteRecibir, precioUnitario: 1, importe: pendienteRecibir, cantidadRecibida: 0, cantidadFacturada: 0, pendienteRecibir, ...mas,
  });
  const PEDIDO = {
    id: "pc1", estado: "Confirmado", ejercicio: 2026, numero: 1, numeroCompleto: "PC2026/000001", proveedorId: null, proveedorTexto: "Cooperativa", fecha: "2026-12-10",
    solicitudOrigenId: null, total: 12, recibidoCompleto: false, lineas: [linea("z", "Zumo", 10), linea("b", "Báscula", 1, { unidad: "caja", factorUnidad: 2 }), linea("g", "Guantes", 3)],
  };

  it("al recibir, una línea puede entrar en dos lotes y cada unidad lleva su número de serie", async () => {
    responder({
      "/compras/pedidos": [PEDIDO],
      "/inventario/almacenes": [{ id: "a1", nombre: "Central" }],
      "/compras/pedidos/pc1/por-recibir": [
        { lineaPedidoId: "z", factorUnidad: 1, trazabilidad: "Lote", vidaUtilDias: 90, diasMinimosVida: 30, unidadStock: "ud" },
        { lineaPedidoId: "b", factorUnidad: 2, trazabilidad: "Serie", vidaUtilDias: null, diasMinimosVida: null, unidadStock: "ud" },
        { lineaPedidoId: "g", factorUnidad: 1, trazabilidad: "Ninguna", vidaUtilDias: null, diasMinimosVida: null, unidadStock: "ud" },
      ],
    });
    post.mockResolvedValue({ avisos: ["«Guantes» no ha entrado en el almacén: no lleva control de stock."] });
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/000001"));
    fireEvent.click(await screen.findByText("Recibir"));
    escribir("Fecha de recepción", "2026-12-10");
    fireEvent.change(await screen.findByLabelText("Lote de Zumo"), { target: { value: "Z-1" } });
    expect(screen.getByText("Sin indicarla, 10/03/2027")).toBeInTheDocument();
    escribir("Caducidad del lote de Zumo", "2026-12-20");
    expect(screen.getByText("Le quedan 10 días y para servirlo hacen falta 30.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Otro lote"));
    escribir("Cantidad del lote 1 de Zumo", "6");
    escribir("Lote 2 de Zumo", "Z-2");
    escribir("Cantidad del lote 2 de Zumo", "3");
    escribir("Lote del proveedor 2 de Zumo", "COOP-9");
    expect(screen.getByText("Suman 9 de 10")).toBeInTheDocument();
    escribir(/Números de serie de Báscula/, "S1");
    expect(screen.getByText("1 de 2")).toBeInTheDocument();

    fireEvent.click(screen.getByText("Registrar recepción"));
    expect(await screen.findByText("Los lotes de «Zumo» suman 9 y entran 10.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();

    escribir("Cantidad del lote 2 de Zumo", "4");
    escribir(/Números de serie de Báscula/, "S1\nS2");
    fireEvent.click(screen.getByText("Registrar recepción"));
    await waitFor(() => expect(post).toHaveBeenCalled());
    const vacio = { caducidad: null, fechaFabricacion: null, loteProveedor: null };
    expect(post.mock.calls[0][1].lineas).toEqual([
      { lineaPedidoId: "z", cantidad: 10, lotes: [{ codigo: "Z-1", cantidad: 6, ...vacio, caducidad: "2026-12-20" }, { codigo: "Z-2", cantidad: 4, ...vacio, loteProveedor: "COOP-9" }] },
      { lineaPedidoId: "b", cantidad: 1, lotes: [{ codigo: "S1", cantidad: null, ...vacio }, { codigo: "S2", cantidad: null, ...vacio }] },
      { lineaPedidoId: "g", cantidad: 3, lote: null },
    ]);
    expect(await screen.findByText(/«Guantes» no ha entrado en el almacén/)).toBeInTheDocument();
  });

  it("el pedido enseña lo que se ha recibido y en qué lotes", async () => {
    responder({
      "/compras/pedidos": [{ ...PEDIDO, lineas: [{ ...PEDIDO.lineas[0], cantidadRecibida: 6, pendienteRecibir: 4 }] }],
      "/compras/pedidos/pc1/albaranes": [{ id: "ac", numeroCompleto: "AC2026/000003", fecha: "2026-12-12", referencia: "ALB-77", almacenNombre: "Central", lineas: [{ lineaPedidoId: "z", descripcion: "Zumo", cantidad: 6, lotes: [{ codigo: "Z-1", cantidad: 6, caducidad: "2027-03-05" }] }] }],
    });
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/000001"));
    const tabla = await screen.findByRole("table", { name: "Recepciones" });
    expect(tabla).toHaveTextContent("AC2026/00000312/12/2026ALB-77Central6 × ZumoZ-1: 6 · cad. 05/03/2027");
  });

  it("una entrada a mano de un artículo por lote pide sus lotes; una salida, no", async () => {
    responder({
      "/inventario/almacenes": [{ id: "a1", codigo: "GEN", nombre: "General", activo: true }],
      "/productos": [{ id: "z", referencia: "ZUMO", nombre: "Zumo", unidad: "ud", controlarStock: true, seguimiento: "Lote", vidaUtilDias: 90 }],
    });
    post.mockResolvedValue({});
    montar(Stock);
    fireEvent.click(await screen.findByText("Entrada"));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText(/^Cantidad/), { target: { value: "5" } });
    fireEvent.click(within(dialogo).getByText("Registrar"));
    expect(await within(dialogo).findByText("«Zumo» va por lotes: indica el lote que entra.")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Lote de Zumo"), { target: { value: "Z-1" } });
    fireEvent.change(within(dialogo).getByLabelText("Fabricación del lote de Zumo"), { target: { value: "2026-12-01" } });
    expect(within(dialogo).getByText("Sin indicarla, 01/03/2027")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/entrada", expect.objectContaining({
      productoId: "z", cantidad: 5, lote: null, lotes: [{ codigo: "Z-1", cantidad: null, caducidad: null, fechaFabricacion: "2026-12-01", loteProveedor: null }],
    })));

    fireEvent.click(await screen.findByText("Salida"));
    expect(within(await screen.findByRole("dialog")).queryByLabelText("Lote de Zumo")).not.toBeInTheDocument();
  });

  it("el diálogo abierto antes de que lleguen los artículos trabaja con el que enseña", async () => {
    let llegan: (l: unknown) => void = () => undefined;
    const productos = new Promise((r) => { llegan = r; });
    get.mockImplementation((r: string) => (r === "/productos" ? productos : Promise.resolve(r === "/inventario/almacenes" ? [{ id: "a1", codigo: "GEN", nombre: "General", activo: true }] : [])));
    post.mockResolvedValue({});
    montar(Stock);
    fireEvent.click(await screen.findByText("Entrada"));
    llegan([{ id: "b", referencia: "BASC", nombre: "Báscula", unidad: "ud", controlarStock: true, seguimiento: "Serie" }]);
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(await within(dialogo).findByLabelText(/Números de serie de Báscula/), { target: { value: "S1" } });
    fireEvent.change(within(dialogo).getByLabelText(/^Cantidad/), { target: { value: "1" } });
    fireEvent.click(within(dialogo).getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/entrada", expect.objectContaining({ productoId: "b", lotes: [expect.objectContaining({ codigo: "S1" })] })));
  });

  it("terminar una orden propone su número como lote y manda el día en que se fabricó", async () => {
    const orden = { id: "of1", ejercicio: 2026, numero: 7, numeroCompleto: "OF2026/0007", productoId: "z", productoNombre: "Zumo", cantidad: 4, almacenId: "a1", fecha: "2026-12-01", estado: "EnCurso", creadoEn: "", terminadaEn: null, componentes: [], lotes: [] };
    responder({
      "/produccion/ordenes": [orden],
      "/inventario/almacenes": [{ id: "a1", nombre: "Central" }],
      "/produccion/ordenes/of1/disponibilidad": { ordenId: "of1", completa: true, componentes: [], trazabilidad: "Lote", lotePropuesto: "OF2026/0007", vidaUtilDias: 60 },
    });
    post.mockResolvedValue({ ...orden, estado: "Terminada", lotes: [{ codigo: "OF2026/0007", cantidad: 4, caducidad: "2027-01-30" }] });
    montar(Produccion);
    fireEvent.click(await screen.findByText("OF2026/0007"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/produccion/ordenes/of1/disponibilidad"));
    fireEvent.click(await screen.findByText("Terminar"));
    expect(await screen.findByLabelText("Lote de Zumo")).toHaveValue("OF2026/0007");
    escribir("Fabricado el", "2026-12-01");
    expect(screen.getByText("Sin indicarla, 30/01/2027")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Terminar orden"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/produccion/ordenes/of1/terminar", { fecha: "2026-12-01", lotes: [expect.objectContaining({ codigo: "OF2026/0007", cantidad: null })] }));
    expect(await screen.findByText("Orden terminada. Lote OF2026/0007.")).toBeInTheDocument();
  });

  it("Caducidades distingue lo que ya no se puede servir y corrige un lote", async () => {
    responder({
      "/inventario/caducidades": [{
        productoId: "z", lote: "Z-1", caducidad: "2027-01-05", diasParaCaducar: 20, caducado: false, stock: 10, loteId: "l1", diasMinimosVida: 30, servible: false,
        origen: "Cooperativa · albarán AC2026/000003", loteProveedor: "COOP-9", observaciones: null, fechaFabricacion: null,
      }],
      "/productos": [{ id: "z", referencia: "ZUMO", nombre: "Zumo" }],
      "/inventario/valoracion": { metodo: "Pmp", fecha: "2026-12-16", valorTotal: 0, lineas: [] },
    });
    put.mockResolvedValue({});
    montar(Caducidades);
    expect(await screen.findByText("No se sirve")).toBeInTheDocument();
    expect(screen.getByText("COOP-9")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Z-1"));
    escribir("Caducidad", "2027-06-05");
    escribir("Observaciones", "Errata del albarán");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/lotes/l1", { caducidad: "2027-06-05", fechaFabricacion: null, loteProveedor: "COOP-9", observaciones: "Errata del albarán" }));
    expect(await screen.findByText("Lote corregido.")).toBeInTheDocument();
  });
});

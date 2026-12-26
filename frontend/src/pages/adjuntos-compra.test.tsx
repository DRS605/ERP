// Los documentos adjuntos de los pedidos, los albaranes y las devoluciones de compra: en su ficha y al registrar un albarán.
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { albaranCompra, rutasDeAlbaranesCompra } from "../lib/albaranesCompra.fixture";
import { devolucionCompra, rutasDeDevolucionesCompra } from "../lib/devolucionesCompra.fixture";
import { pedidoCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { ProveedorToast } from "../lib/toast";
import { AlbaranesCompra } from "./AlbaranesCompra";
import { DevolucionesCompra } from "./DevolucionesCompra";
import { PedidosCompra } from "./PedidosCompra";

const FIRMADO = { id: "ad1", nombre: "albarán firmado.pdf", tipo: "application/pdf", tamano: 51200, usuario: "Ana", creadoEn: "2026-12-20T10:00:00Z" };
const [PEDIDO, ALBARAN, DEVOLUCION] = [pedidoCompra(), albaranCompra(), devolucionCompra()];

let rutas: Record<string, unknown>;
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/pedidos-compra/:id?", element: <PedidosCompra /> }, { path: "/albaranes-compra/:id?", element: <AlbaranesCompra /> }, { path: "/devoluciones-compra/:id?", element: <DevolucionesCompra /> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}

beforeEach(() => {
  permisos.sin = "";
  rutas = { ...rutasDePedidos(PEDIDO), ...rutasDeAlbaranesCompra(ALBARAN), ...rutasDeDevolucionesCompra(DEVOLUCION), [`/compras/albaranes/${ALBARAN.id}/adjuntos`]: [FIRMADO] };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  URL.createObjectURL = vi.fn(() => "blob:1");
  URL.revokeObjectURL = vi.fn();
  get.mockImplementation((ruta: string) => Promise.resolve(rutas[ruta.split("?")[0]] ?? []));
});

describe("Adjuntos de compras", () => {
  it.each([["pedidos-compra", "pedidos", PEDIDO.id], ["albaranes-compra", "albaranes", ALBARAN.id], ["devoluciones-compra", "devoluciones", DEVOLUCION.id]])("%s tiene su pestaña", async (pantalla, api, id) => {
    montar(`/${pantalla}/${id}`);
    fireEvent.click(await screen.findByRole("tab", { name: "Adjuntos" }));
    await waitFor(() => expect(get).toHaveBeenCalledWith(`/compras/${api}/${id}/adjuntos`));
    expect(await screen.findByRole("button", { name: "Adjuntar documento" })).toBeTruthy();
  });

  it("añade el albarán firmado y quita el que sobra", async () => {
    const ruta = `/compras/albaranes/${ALBARAN.id}/adjuntos`;
    const nuevo = { ...FIRMADO, id: "ad2", nombre: "foto.png", tipo: "image/png" };
    post.mockResolvedValue([FIRMADO, nuevo]);
    del.mockResolvedValue([nuevo]);
    montar(`/albaranes-compra/${ALBARAN.id}`);
    fireEvent.click(await screen.findByRole("tab", { name: "Adjuntos" }));
    expect(await screen.findByText("albarán firmado.pdf")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Seleccionar documentos adjuntos"), { target: { files: [new File(["x"], "foto.png", { type: "image/png" })] } });
    await waitFor(() => expect(post).toHaveBeenCalledWith(ruta, expect.objectContaining({ nombre: "foto.png" })));
    expect(await screen.findByText("foto.png")).toBeTruthy();
    fireEvent.click(within(screen.getByText("albarán firmado.pdf").closest("li")!).getByRole("button", { name: /Quitar/ }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith(`${ruta}/ad1`));
    await waitFor(() => expect(screen.queryByText("albarán firmado.pdf")).toBeNull());
  });

  it("quien solo consulta los ve sin poder cambiarlos", async () => {
    permisos.sin = "compra.gestionar";
    montar(`/albaranes-compra/${ALBARAN.id}`);
    fireEvent.click(await screen.findByRole("tab", { name: "Adjuntos" }));
    expect(await screen.findByText("albarán firmado.pdf")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Adjuntar documento" })).toBeNull();
    expect(screen.queryByRole("button", { name: /Quitar/ })).toBeNull();
  });
});

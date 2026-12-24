// A3c2a: consumos internos en la pantalla de Stock (registrar a su coste, anular y listar) y los datos que faltaban en los
// movimientos (coste, caducidad y ubicación).
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post } }));
const permiso = vi.hoisted(() => ({ gestionar: true }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permiso.gestionar || p === "inventario.leer", token: "t", usuario: null, empresa: null } }));

import { existenciasDePrueba, renglonDePrueba } from "../lib/reservas.fixture";
import { Stock } from "./Stock";

const ALMACENES = [{ id: "a1", codigo: "GEN", nombre: "General", activo: true }, { id: "a2", codigo: "OBR", nombre: "Obra", activo: true }];
const ARTICULOS = [
  { id: "p1", referencia: "ART-1", nombre: "Guantes", unidad: "par", controlarStock: true },
  { id: "p2", referencia: "ART-2", nombre: "Transporte", unidad: "ud", controlarStock: false },
];
const existencia = (almacenId: string, lote: string | null, cantidad: number) =>
  ({ productoId: "p1", almacenId, almacenNombre: almacenId === "a1" ? "General" : "Obra", ubicacionId: null, ubicacionCodigo: null, cantidad, lote });
const consumo = (id: string, importe: number, anuladoEl: string | null) => ({
  id, fecha: "2026-12-10", productoId: "p1", articuloReferencia: "ART-1", articulo: "Guantes", unidad: "par", almacenId: "a1", almacen: "General", lote: "L1",
  cantidad: 4, costeUnitario: importe / 4, importe, centroCosteId: "c1", centroCoste: "CC01 · Taller", proyectoId: "o1", proyecto: "2026/1 · Nave 2", motivo: "Reparación", referencia: null, anuladoEl,
});

function responder(ruta: string): Promise<unknown> {
  if (ruta === "/inventario/almacenes") return Promise.resolve(ALMACENES);
  if (ruta === "/productos") return Promise.resolve(ARTICULOS);
  if (ruta.startsWith("/inventario/existencias")) return Promise.resolve(existenciasDePrueba([renglonDePrueba({ articulo: "Guantes", codigo: "ART-1", unidad: "par", almacenId: "a1", almacen: "General", lote: "L2", fisico: 5, disponible: 5, estado: "Servible" })], "Sitio"));
  if (ruta === "/inventario/stock/producto/p1") return Promise.resolve([existencia("a2", "L1", 7), existencia("a1", "L1", 3), existencia("a1", "L2", 5), existencia("a1", "L3", 0)]);
  if (ruta === "/inventario/ubicaciones") return Promise.resolve([{ id: "u1", almacenId: "a1", codigo: "A-01", nombre: "Pasillo A" }, { id: "u2", almacenId: "a2", codigo: "B-01", nombre: null }]);
  if (ruta === "/inventario/consumos/destinos") return Promise.resolve({ centros: [{ id: "c1", nombre: "CC01 · Taller" }], proyectos: [{ id: "o1", nombre: "2026/1 · Nave 2" }] });
  if (ruta.startsWith("/inventario/coste/p1")) {
    const n = Number(ruta.split("cantidad=")[1]);
    return Promise.resolve({ metodo: "Pmp", cantidad: n, costeUnitario: 2.75, importe: n * 2.75, centroCosteId: centroDelArticulo });
  }
  if (ruta.startsWith("/inventario/consumos?")) return Promise.resolve([consumo("m1", 11, null), consumo("m2", 8, "2026-12-12")]);
  return Promise.resolve([]);
}
let centroDelArticulo: string | null = null;
const montar = () => {
  render(<ProveedorToast><Stock /></ProveedorToast>);
  fireEvent.click(screen.getByRole("button", { name: "Por ubicación y lote" }));
};
const limpio = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ");

describe("Stock: consumos internos", () => {
  beforeEach(() => {
    get.mockReset();
    post.mockReset();
    get.mockImplementation(responder);
    permiso.gestionar = true;
    centroDelArticulo = null;
  });

  it("propone el centro por defecto del artículo, y «Sin centro» es que no vaya a ninguno", async () => {
    centroDelArticulo = "c1";
    post.mockResolvedValue({ importe: 2.75 });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Consumir Guantes" }));
    const en = within(await screen.findByRole("dialog", { name: "Consumo interno" }));
    await waitFor(() => expect(en.getByLabelText("Centro de coste")).toHaveValue("c1"));
    fireEvent.change(en.getByLabelText("Cantidad (par)"), { target: { value: "1" } });
    fireEvent.change(en.getByLabelText("Centro de coste"), { target: { value: "" } });
    await waitFor(() => expect(en.getByLabelText("Origen")).toHaveDisplayValue("General · lote L2: 5 pares"));
    expect(en.getByLabelText("Centro de coste")).toHaveValue("");
    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/consumo", expect.objectContaining({ centroCosteId: null, sinCentro: true })));
  });

  it("registra un consumo desde su línea de existencias, enseñando antes a qué coste sale", async () => {
    post.mockResolvedValue({ importe: 11 });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Consumir Guantes" }));
    const dialogo = await screen.findByRole("dialog", { name: "Consumo interno" });
    const en = within(dialogo);
    await waitFor(() => expect(en.getByLabelText("Origen")).toHaveDisplayValue("General · lote L2: 5 pares"));
    // Solo lo que lleva stock, y de dónde hay algo que sacar.
    expect(within(en.getByLabelText("Artículo")).queryByText("Transporte")).toBeNull();
    expect(en.getByLabelText("Origen").querySelectorAll("option")).toHaveLength(3);

    fireEvent.change(en.getByLabelText("Cantidad (par)"), { target: { value: "4" } });
    fireEvent.change(en.getByLabelText("Centro de coste"), { target: { value: "c1" } });
    fireEvent.change(en.getByLabelText("Motivo"), { target: { value: " Reparación " } });
    await waitFor(() => expect(limpio(dialogo)).toContain("Coste unitario 2,75 € (precio medio ponderado). Importe del consumo: 11,00 €"));
    fireEvent.change(en.getByLabelText("Otro coste unitario (€)"), { target: { value: "3" } });
    expect(limpio(dialogo)).toContain("Coste unitario 3,00 € (indicado). Importe del consumo: 12,00 €");
    fireEvent.change(en.getByLabelText("Otro coste unitario (€)"), { target: { value: "" } });

    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/consumo", expect.objectContaining({
      productoId: "p1", almacenId: "a1", ubicacionId: null, lote: "L2", cantidad: 4, costeUnitario: null, centroCosteId: "c1", sinCentro: false, proyectoId: null, motivo: "Reparación", referencia: null,
    })));
    expect(limpio(await screen.findByText(/Consumo registrado/))).toBe("Consumo registrado: 4 pares de Guantes por 11,00 €.");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("propone el almacén a la vista y no deja registrar sin artículo, cantidad o existencias", async () => {
    montar();
    await screen.findByText("Guantes");
    fireEvent.click(screen.getByRole("button", { name: "Consumo interno" }));
    const en = within(await screen.findByRole("dialog", { name: "Consumo interno" }));
    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    expect(await en.findByText("Selecciona un artículo.")).toBeInTheDocument();
    fireEvent.change(en.getByLabelText("Artículo"), { target: { value: "p1" } });
    await waitFor(() => expect(en.getByLabelText("Origen")).toHaveDisplayValue("General · lote L1: 3 pares"));
    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    expect(await en.findByText("Indica una cantidad mayor que cero.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });

  it("lista los consumos con su destino, no suma los anulados y anula tras confirmar", async () => {
    post.mockResolvedValue({});
    const confirmar = vi.spyOn(window, "confirm").mockReturnValue(true);
    montar();
    await screen.findByText("Guantes");
    fireEvent.click(screen.getByRole("button", { name: "Consumos internos" }));
    expect(await screen.findByText("Anulado el 12/12/2026")).toBeInTheDocument();
    expect(get.mock.calls.some(([r]) => /^\/inventario\/consumos\?desde=\d{4}-\d{2}-01&hasta=\d{4}-\d{2}-\d{2}$/.test(r))).toBe(true);
    expect(screen.getAllByText("CC01 · Taller").length).toBeGreaterThan(0);
    expect(limpio(document.querySelector("tfoot") as HTMLElement)).toContain("11,00 €");

    fireEvent.click(screen.getByRole("button", { name: "Anular el consumo de Guantes del 10/12/2026" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/consumos/m1/anular"));
    expect(confirmar.mock.calls[0][0]).toContain("¿Anular el consumo de 4 pares de Guantes? Vuelve a General y se descuenta del proyecto");
    confirmar.mockRestore();
  });

  it("sin permiso para mover el almacén, solo se consulta", async () => {
    permiso.gestionar = false;
    montar();
    await screen.findByText("Guantes");
    expect(screen.queryByRole("button", { name: "Entrada" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Consumir Guantes" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Consumos internos" }));
    expect(await screen.findByText("Anulado el 12/12/2026")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Anular/ })).toBeNull();
  });

  it("una entrada lleva su coste, su lote con caducidad y su ubicación; un traspaso, la de destino", async () => {
    post.mockResolvedValue({});
    montar();
    await screen.findByText("Guantes");
    fireEvent.click(screen.getByRole("button", { name: "Entrada" }));
    let en = within(await screen.findByRole("dialog", { name: "Entrada · General" }));
    fireEvent.change(en.getByLabelText("Cantidad (par)"), { target: { value: "10" } });
    fireEvent.change(en.getByLabelText("Coste unitario (€)"), { target: { value: "2.5" } });
    expect(en.getByLabelText("Caducidad")).toBeDisabled();
    fireEvent.change(en.getByLabelText("Lote"), { target: { value: "L9" } });
    fireEvent.change(en.getByLabelText("Caducidad"), { target: { value: "2027-06-30" } });
    fireEvent.change(await en.findByLabelText("Ubicación"), { target: { value: "u1" } });
    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/entrada", expect.objectContaining({ cantidad: 10, costeUnitario: 2.5, lote: "L9", caducidad: "2027-06-30", ubicacionId: "u1", almacenId: "a1" })));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(screen.getByRole("button", { name: "Traspaso" }));
    en = within(await screen.findByRole("dialog", { name: "Traspaso · General" }));
    fireEvent.change(en.getByLabelText("Cantidad (par)"), { target: { value: "2" } });
    fireEvent.change(await en.findByLabelText("A la ubicación"), { target: { value: "u2" } });
    fireEvent.click(en.getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/traspaso", expect.objectContaining({ cantidad: 2, almacenOrigenId: "a1", almacenDestinoId: "a2", ubicacionOrigenId: null, ubicacionDestinoId: "u2" })));
  });
});

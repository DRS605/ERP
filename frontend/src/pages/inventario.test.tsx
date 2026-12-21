import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Almacenes } from "./Almacenes";
import { Stock } from "./Stock";
import { Recuentos } from "./Recuentos";
import { Caducidades } from "./Caducidades";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const ALM = [{ id: "a1", codigo: "ALM01", nombre: "Central", activo: true, esCompartido: false }];
const PROD = [{ id: "p1", referencia: "REF1", nombre: "Tornillo" }];

describe("Inventario: almacenes, stock, recuentos, caducidades", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); });

  it("Almacenes lista y abre sus ubicaciones", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r.startsWith("/inventario/ubicaciones")) return Promise.resolve([{ id: "u1", almacenId: "a1", codigo: "A-01", nombre: "Pasillo A" }]);
      return Promise.resolve([]);
    });
    montar(Almacenes);
    expect(await screen.findByText("Central")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Central"));
    expect(await screen.findByText("A-01")).toBeInTheDocument();
  });

  it("Almacenes comparte un almacén con el grupo", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      return Promise.resolve([]);
    });
    put.mockResolvedValue({ ...ALM[0], esCompartido: true });
    montar(Almacenes);
    expect(await screen.findByText("Central")).toBeInTheDocument();
    expect(screen.getByText("Privado")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Compartir"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/almacenes/a1/compartir", { compartido: true }));
  });

  it("Stock muestra existencias y registra una entrada", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r.startsWith("/inventario/stock/almacen/")) return Promise.resolve([{ productoId: "p1", almacenId: "a1", almacenNombre: "Central", ubicacionId: null, ubicacionCodigo: null, cantidad: 50, lote: null }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar(Stock);
    expect(await screen.findByText("Tornillo")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Entrada"));
    fireEvent.change(await screen.findByLabelText("Cantidad"), { target: { value: "10" } });
    fireEvent.click(screen.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/entrada", expect.objectContaining({ productoId: "p1", cantidad: 10, almacenId: "a1" })));
  });

  it("Stock: el kardex nombra los tipos de movimiento del libro de existencias", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r.startsWith("/inventario/stock/almacen/")) return Promise.resolve([{ productoId: "p1", almacenId: "a1", almacenNombre: "Central", ubicacionId: null, ubicacionCodigo: null, cantidad: 5, lote: null }]);
      if (r.startsWith("/inventario/kardex/p1")) return Promise.resolve({ productoId: "p1", saldoInicial: 0, saldoFinal: 5, lineas: [
        { fecha: "2026-12-01", tipo: "Venta", cantidad: -3, saldo: 7, almacenId: "a1", lote: null, motivo: null, referencia: "F-1" },
        { fecha: "2026-12-02", tipo: "DevolucionVenta", cantidad: 1, saldo: 8, almacenId: "a1", lote: null, motivo: null, referencia: "F-1" },
      ] });
      return Promise.resolve([]);
    });
    montar(Stock);
    expect(await screen.findByText("Tornillo")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Tornillo"));
    expect(await screen.findByText("Devolución de venta")).toBeInTheDocument();
    expect(screen.getByText("Venta")).toBeInTheDocument();
  });

  it("Recuentos abre un recuento nuevo", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/inventario/recuentos") return Promise.resolve([]);
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r === "/inventario/recuentos/r1") return Promise.resolve({ id: "r1", almacenId: "a1", almacenNombre: "Central", descripcion: null, fecha: "2026-12-16", estado: "Abierto", creadoEn: "2026-12-16T10:00:00Z", aplicadoEn: null, lineas: 1, contadas: 0, diferenciaNeta: 0, detalle: [{ id: "l1", productoId: "p1", ubicacionId: null, ubicacionCodigo: null, lote: null, stockTeorico: 50, cantidadContada: null, contada: false, diferencia: 0 }] });
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ id: "r1" });
    montar(Recuentos);
    expect(await screen.findByText(/No hay recuentos/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Abrir recuento"));
    fireEvent.click(await screen.findByText("Abrir"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos", expect.objectContaining({ almacenId: "a1" })));
  });

  it("Recuentos avisa del stock movido después de abrir el recuento", async () => {
    const linea = (id: string, teo: number, actual: number) => ({ id, productoId: "p1", ubicacionId: null, ubicacionCodigo: null, lote: id, stockTeorico: teo, stockActual: actual, cantidadContada: null, contada: false, diferencia: 0 });
    get.mockImplementation((r: string) => {
      if (r === "/inventario/recuentos") return Promise.resolve([{ id: "r1", almacenId: "a1", almacenNombre: "Central", descripcion: null, fecha: "2026-12-16", estado: "Abierto", creadoEn: "2026-12-16T10:00:00Z", aplicadoEn: null, lineas: 2, contadas: 0, diferenciaNeta: 0 }]);
      if (r === "/inventario/almacenes") return Promise.resolve(ALM);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r === "/inventario/recuentos/r1") return Promise.resolve({ id: "r1", almacenId: "a1", almacenNombre: "Central", descripcion: null, fecha: "2026-12-16", estado: "Abierto", creadoEn: "2026-12-16T10:00:00Z", aplicadoEn: null, lineas: 2, contadas: 0, diferenciaNeta: 0, detalle: [linea("L1", 50, 47), linea("L2", 8, 8)] });
      return Promise.resolve([]);
    });
    montar(Recuentos);
    fireEvent.click(await screen.findByText("Central"));
    expect(await screen.findByText("ahora 47")).toBeInTheDocument();
    expect(screen.queryByText("ahora 8")).not.toBeInTheDocument();
  });

  it("Caducidades muestra lotes en aviso y la valoración", async () => {
    get.mockImplementation((r: string) => {
      if (r.startsWith("/inventario/caducidades")) return Promise.resolve([{ productoId: "p1", lote: "L1", caducidad: "2026-12-20", diasParaCaducar: 4, caducado: false, stock: 10 }]);
      if (r === "/productos") return Promise.resolve(PROD);
      if (r.startsWith("/inventario/valoracion")) {
        const anterior = r.endsWith("?fecha=2026-06-30");
        return Promise.resolve({ metodo: "Pmp", fecha: anterior ? "2026-06-30" : "2026-12-21", valorTotal: 100, lineas: [{ productoId: "p1", referencia: "REF1", nombre: "Tornillo", cantidad: anterior ? 20 : 50, costeUnitario: 2, valor: anterior ? 40 : 100 }] });
      }
      return Promise.resolve([]);
    });
    montar(Caducidades);
    expect(await screen.findByText("L1")).toBeInTheDocument();
    expect(await screen.findByText("Valoración de existencias por precio medio ponderado")).toBeInTheDocument();
    expect(screen.getByLabelText("Valoradas a")).toHaveValue("2026-12-21");
    fireEvent.change(screen.getByLabelText("Valoradas a"), { target: { value: "2026-06-30" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/valoracion?fecha=2026-06-30"));
    expect(await screen.findByText("Valoración a 30/06/2026")).toBeInTheDocument();
  });
});

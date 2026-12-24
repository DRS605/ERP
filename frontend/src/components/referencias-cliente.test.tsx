import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";

const { get, post, put, del, tienePermiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), tienePermiso: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso, empresa: { id: "e1", razonSocial: "Frutas Levante" }, usuario: null, token: null } }));

import { conPrecios } from "../lib/preciosVenta";
import { hoyIso } from "../lib/hoy";
import { porQueNoVale, type ReferenciaCliente } from "../lib/referenciasCliente";
import type { PrecioResuelto } from "../lib/tarifas";
import { conLeida, cuerpoLineaAlbaran, lineaLibre, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { DescripcionLinea } from "./DescripcionLinea";
import { ReferenciasDelArticulo, ReferenciasDelCliente } from "./ReferenciasCliente";

const referencia = (c: Partial<ReferenciaCliente> = {}): ReferenciaCliente => ({
  id: "r1", clienteId: "c1", tipoClienteId: null, dueno: "Bar Pepe", codigoCliente: "12", productoId: "p1", referencia: "ACE", articulo: "Aceite", articuloActivo: true, codigo: "77-A", nombre: "Aceite oliva 1 l",
  codigoBarras: null, desde: null, hasta: null, notas: null, vigente: true, repetida: null, ...c,
});
const ACEITE = { id: "p1", nombre: "Aceite", referencia: "ACE", unidad: "ud", unidades: [], precioUnitario: 12, precioCompra: 5, porcentajeIva: 10 };
const lectura = (c: object = {}) => ({
  columnas: [{ indice: 0, nombre: "Su cód.", ejemplo: "77-A" }, { indice: 1, nombre: "Ref", ejemplo: "ACE" }], mapa: { CodigoCliente: 0, Codigo: 1 }, falta: null,
  referencias: {
    aplicadas: false, cambian: 1, filas: [
      { fila: 2, codigoArticulo: "ACE", productoId: "p1", articulo: "Aceite", codigo: "77-B", nombre: null, codigoBarras: null, estado: "Cambia", antes: "77-A", motivo: null },
      { fila: 3, codigoArticulo: "ZZZ", productoId: null, articulo: null, codigo: "99", nombre: null, codigoBarras: null, estado: "SinArticulo", antes: null, motivo: "No hay ningún artículo con ese código." },
    ],
  }, ...c,
});

beforeEach(() => {
  [get, post, put, del, tienePermiso].forEach((f) => f.mockReset());
  tienePermiso.mockReturnValue(true);
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta === "/referencias-cliente?clienteId=c1" ? { nombre: "Bar Pepe", tipoId: "tc1", tipo: "Horeca", deSuTipo: 2, referencias: [referencia(), referencia({ id: "r2", productoId: "p2", articulo: "Vinagre", referencia: "VIN", repetida: "Aceite" })] }
      : ruta.startsWith("/productos/buscar") ? { elementos: [ACEITE], total: 1 }
        : ruta.startsWith("/clientes/buscar") ? { elementos: [{ id: "c2", codigo: "20", nombre: "Hotel Mar" }], total: 1 }
          : ruta === "/productos/p1/referencias-cliente" ? [referencia(), referencia({ id: "r3", clienteId: null, tipoClienteId: "tc1", dueno: "Horeca", codigoCliente: null, codigo: "H-1", hasta: "2020-01-31", vigente: false })] : []));
  post.mockResolvedValue(referencia());
  put.mockResolvedValue(referencia());
  del.mockResolvedValue(undefined);
});

describe("referencias de un cliente", () => {
  it("dice cuántas le vienen de su tipo, avisa de la repetida y las cuenta", async () => {
    const contar = vi.fn();
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} onContar={contar} />);
    expect(await screen.findByText(/se aplican las de su tipo, Horeca: 2 referencias/)).toBeInTheDocument();
    expect(within(screen.getByText("Vinagre").closest("tr")!).getByText("También Aceite")).toBeInTheDocument();
    expect(contar).toHaveBeenCalledWith(2);
  });

  it("añade la de un artículo", async () => {
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "+ Añadir referencia" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Referencia de Bar Pepe" }));
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    expect(await dialogo.findByText("Selecciona el artículo.")).toBeInTheDocument();
    fireEvent.change(dialogo.getByLabelText("Artículo"), { target: { value: "ace" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Aceite/ }));
    fireEvent.change(dialogo.getByLabelText("Código del cliente"), { target: { value: " 77-A " } });
    fireEvent.change(dialogo.getByLabelText("Desde"), { target: { value: "2027-01-01" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/referencias-cliente", { clienteId: "c1", productoId: "p1", codigo: "77-A", nombre: null, codigoBarras: null, desde: "2027-01-01", hasta: null, notas: null }));
    expect(await screen.findByText("Referencia guardada: 77-A, Aceite.")).toBeInTheDocument();
  });

  it("cambia y quita una", async () => {
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByText("Aceite", { selector: "td" }));
    let dialogo = within(screen.getByRole("dialog", { name: "77-A, de Bar Pepe" }));
    fireEvent.change(dialogo.getByLabelText("Nombre del cliente"), { target: { value: "" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/referencias-cliente/r1", expect.objectContaining({ codigo: "77-A", nombre: null, productoId: "p1" })));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(screen.getByText("Aceite", { selector: "td" }));
    dialogo = within(screen.getByRole("dialog", { name: "77-A, de Bar Pepe" }));
    fireEvent.click(dialogo.getByRole("button", { name: "Quitar la referencia" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/referencias-cliente/r1"));
  });

  it("importa las de un fichero, diciendo antes qué cambia", async () => {
    post.mockResolvedValue(lectura());
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "Importar de Excel" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Importar referencias" }));
    fireEvent.change(dialogo.getByLabelText("Fichero de Excel o CSV"), { target: { files: [new File(["a;b"], "refs.csv")] } });
    expect(await dialogo.findByText("No hay ningún artículo con ese código.")).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/referencias-cliente/importar", expect.objectContaining({ clienteId: "c1", desde: null, previsualizar: true }));
    fireEvent.click(dialogo.getByRole("button", { name: "Asignar a 1 artículo" }));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/referencias-cliente/importar", expect.objectContaining({ previsualizar: false, mapa: { CodigoCliente: 0, Codigo: 1 } })));
    expect(await screen.findByText("Referencias asignadas en 1 artículo.")).toBeInTheDocument();
  });

  it("copia las de otro y dice cuántas se quedan como estaban", async () => {
    post.mockResolvedValue({ copiadas: 3, yaTenia: 1 });
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "Copiar de otro" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Copiar las referencias de otro" }));
    fireEvent.change(dialogo.getByLabelText("Cliente"), { target: { value: "hotel" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Hotel Mar/ }));
    fireEvent.click(dialogo.getByRole("button", { name: "Copiar" }));
    expect(await screen.findByText("Copiadas 3 referencias de Hotel Mar. 1 artículo sin cambios: con referencia propia.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/referencias-cliente/copia", { clienteId: "c1", deClienteId: "c2" });
  });

  it("sin permiso solo se ven", async () => {
    tienePermiso.mockReturnValue(false);
    render(<ReferenciasDelCliente dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByText("Aceite", { selector: "td" }));
    expect(screen.queryByRole("button", { name: "Importar de Excel" })).toBeNull();
    expect(within(screen.getByRole("dialog")).queryByRole("button", { name: "Guardar" })).toBeNull();
  });
});

describe("cómo llaman los clientes a un artículo", () => {
  it("enseña la de cada uno y añade la de otro cliente", async () => {
    render(<ReferenciasDelArticulo articulo={{ id: "p1", referencia: "ACE", nombre: "Aceite" }} soloLectura={false} />);
    const deTipo = within((await screen.findByText("H-1")).closest("tr")!);
    expect(deTipo.getByText("Tipo de cliente")).toBeInTheDocument();
    expect(deTipo.getByText("Hasta el 31/01/2020")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir referencia de cliente" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Cliente" }), { target: { value: "hotel" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Hotel Mar/ }));
    const dialogo = within(screen.getByRole("dialog", { name: "Referencia de Hotel Mar" }));
    fireEvent.change(dialogo.getByLabelText("Código del cliente"), { target: { value: "HM-9" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/referencias-cliente", expect.objectContaining({ clienteId: "c2", productoId: "p1", codigo: "HM-9" })));
  });

  it("dice por qué no vale hoy", () => {
    const hoy = hoyIso();
    expect(porQueNoVale(referencia(), hoy)).toBe("");
    expect(porQueNoVale(referencia({ vigente: false, desde: "2099-02-01" }), hoy)).toBe("Desde el 01/02/2099");
    expect(porQueNoVale(referencia({ vigente: false }), hoy)).toBe("Sustituida por otra");
  });
});

describe("en las líneas de venta", () => {
  const precio = (nombre: string | null): PrecioResuelto => ({
    productoId: "p1", precio: 12, precioSinDescuento: 12, descuentoPorcentaje: 0, precioConIva: 14.52, origen: "Catalogo", tarifaId: null, tarifaNombre: null, ambito: null, cantidadDesde: 0, hasta: null, permiteCambiar: true,
    faltaCambio: null, sobre: null, delCliente: { codigo: "77-A", nombre },
  });
  const linea = (c: Partial<LineaEnAlbaran> = {}): LineaEnAlbaran => ({ ...lineaLibre("IVA21"), aMano: false, productoId: "p1", descripcion: "Aceite", nombreArticulo: "Aceite", ...c });
  const pedir = (l: LineaEnAlbaran, nombre: string | null) => conPrecios([l], [{ productoId: "p1", cantidad: 1 }], [precio(nombre)])[0];

  it("toma el nombre que le da el cliente, salvo que se haya escrito otro", () => {
    const suya = pedir(linea(), "Aceite oliva 1 l");
    expect(suya.descripcion).toBe("Aceite oliva 1 l");
    // Al cambiar a un cliente que no le da nombre vuelve el nuestro.
    expect(pedir(suya, null).descripcion).toBe("Aceite");
    expect(pedir(linea({ descripcion: "Aceite de regalo" }), "Aceite oliva 1 l").descripcion).toBe("Aceite de regalo");
    // La de un documento guardado se queda como estaba.
    expect(pedir(linea({ nombreArticulo: undefined }), "Aceite oliva 1 l").descripcion).toBe("Aceite");
  });

  it("el nombre del artículo lo pone el servidor; el escrito va tal cual", () => {
    expect(cuerpoLineaAlbaran(linea()).descripcion).toBeNull();
    expect(cuerpoLineaAlbaran(linea({ descripcion: "Aceite de regalo" })).descripcion).toBe("Aceite de regalo");
  });

  it("al leer su código entra con su nombre", () => {
    const leido = { producto: ACEITE, delCliente: { codigo: "77-A", nombre: "Aceite oliva 1 l" }, cantidad: 6 } as unknown as Parameters<typeof conLeida>[1];
    expect(conLeida([], leido)[0]).toMatchObject({ descripcion: "Aceite oliva 1 l", nombreArticulo: "Aceite", cantidad: 6 });
  });

  it("en el documento hecho sale debajo de la descripción", () => {
    render(<DescripcionLinea linea={{ descripcion: "Aceite", cantidad: 1, referenciaCliente: "77-A" }} />);
    expect(screen.getByText("Ref. cliente 77-A")).toBeInTheDocument();
  });
});

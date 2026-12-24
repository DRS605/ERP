import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "../lib/api";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import {
  almacenDePartida, almacenesDeEntrada, almacenesDeTraspaso, almacenesEnUso, cuerpoAlmacen, cuerpoSerie, cuerpoUbicacion, formularioAlmacenDe, formularioAlmacenVacio,
  formularioSerieVacio, formularioUbicacionDe, type AlmacenCompleto, type UbicacionCompleta, type UbicacionOcupada,
} from "../lib/almacenes";
import { Almacenes } from "./Almacenes";

const almacen = (cambio: Partial<AlmacenCompleto>): AlmacenCompleto => ({
  id: "a1", codigo: "CEN", nombre: "Central", activo: true, esCompartido: false, empresaId: "e1", tipo: "Propio", clienteId: null, proveedorId: null, depositario: null, matricula: null, sirveVentas: true,
  direccion: { calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES" }, responsable: null, telefono: null, email: null, horario: null, ubicacionEntradaId: null, centroCosteId: null,
  observaciones: null, bloqueado: false, motivoBloqueo: null, bloqueadoDesde: null, esPrincipal: false, esPropio: true, ubicaciones: 0, articulos: 0, ...cambio,
});
const ubicacion = (cambio: Partial<UbicacionCompleta>): UbicacionCompleta => ({
  id: "u1", almacenId: "a1", codigo: "A-01", nombre: "A-01", tipo: "Almacenaje", zona: null, pasillo: "A", estanteria: null, altura: null, hueco: null, ordenPicking: null, cargaMaximaKg: null,
  capacidadPales: null, volumenM3: null, observaciones: null, activa: true, bloqueada: false, motivoBloqueo: null, bloqueadaDesde: null, ...cambio,
});
const con = (u: Partial<UbicacionCompleta>, resto: Partial<UbicacionOcupada> = {}): UbicacionOcupada => ({ ubicacion: ubicacion(u), articulos: 0, kilos: 0, metros: 0, sobrecargada: false, ...resto });

const CENTRAL = almacen({ esPrincipal: true, ubicaciones: 2, articulos: 5, direccion: { calle: "Pol. Norte 3", codigoPostal: "30001", poblacion: "Murcia", provincia: "Murcia", pais: "ES" } });
const NAVE = almacen({ id: "a2", codigo: "NAV", nombre: "Nave 2", bloqueado: true, motivoBloqueo: "obras" });
const VIEJO = almacen({ id: "a3", codigo: "VIE", nombre: "El viejo", activo: false });

let datos: Record<string, unknown>;
beforeEach(() => {
  for (const f of [get, post, put, del]) f.mockReset();
  permisos.sin = "";
  localStorage.clear();
  datos = {
    "/inventario/almacenes": [CENTRAL, NAVE, VIEJO],
    "/inventario/almacenes/a1/ubicaciones": [con({}, { articulos: 2, kilos: 900, sobrecargada: true }), con({ id: "u2", codigo: "A-02", nombre: "Fondo", bloqueada: true, motivoBloqueo: "goteras" })],
    "/inventario/ubicaciones?almacenId=a1": [ubicacion({}), ubicacion({ id: "u2", codigo: "A-02", bloqueada: true })],
    "/inventario/almacenes/a1/contenido": [{ productoId: "p1", referencia: "TOM", articulo: "Tomate", unidad: "kg", ubicacionId: "u2", ubicacion: "A-02", lote: "L-1", caducidad: "2027-01-03", cantidad: 40, retenido: "la ubicación A-02 está bloqueada (goteras)" }],
    "/centros-coste?soloActivos=true": [{ id: "c1", codigo: "CC1", nombre: "Taller", activo: true }],
    "/productos/etiquetas/formatos": [{ codigo: "70x37", nombre: "70 × 37 mm", columnas: 3, filas: 8, ancho: 70, alto: 37, porHoja: 24, esRollo: false }],
  };
  get.mockImplementation((ruta: string) => (ruta in datos ? Promise.resolve(datos[ruta]) : Promise.resolve([])));
  put.mockImplementation((_: string, c: object) => Promise.resolve({ ...CENTRAL, ...c }));
});

function abrir(ruta = "/almacenes") {
  return render(
    <MemoryRouter initialEntries={[ruta]}><ProveedorToast><Routes>
      <Route path="/almacenes/:id?" element={<Almacenes />} />
      <Route path="/productos/:id" element={<p>Ficha del artículo</p>} />
    </Routes></ProveedorToast></MemoryRouter>,
  );
}
const pestana = (nombre: RegExp) => fireEvent.click(screen.getByRole("tab", { name: nombre }));

describe("Qué almacén vale para cada cosa", () => {
  const TRANSITO = almacen({ id: "a4", nombre: "Tránsito", tipo: "Transito" });
  const lista = [NAVE, TRANSITO, VIEJO, CENTRAL];

  it("de uno bloqueado se saca, pero no entra nada; a uno de tránsito solo se traspasa", () => {
    expect(almacenesEnUso(lista).map((a) => a.id)).toEqual(["a2", "a4", "a1"]);
    expect(almacenesDeEntrada(lista).map((a) => a.id)).toEqual(["a1"]);
    expect(almacenesDeTraspaso(lista).map((a) => a.id)).toEqual(["a4", "a1"]);
  });

  it("se empieza por el principal", () => {
    expect(almacenDePartida(lista)).toBe("a1");
    expect(almacenDePartida([NAVE])).toBe("a2");
    expect(almacenDePartida([])).toBe("");
  });
});

describe("Lo que se guarda", () => {
  it("un depósito lleva a quien tiene la mercancía, y solo él", () => {
    const f = { ...formularioAlmacenVacio(), codigo: " DEP ", nombre: "Depósito", tipo: "Deposito" as const, matricula: "1234BBB" };
    expect(() => cuerpoAlmacen(f)).toThrow("Indica qué cliente tiene la mercancía.");
    expect(cuerpoAlmacen({ ...f, deposito: "proveedor", depositarioId: "p9" })).toMatchObject({ codigo: "DEP", clienteId: null, proveedorId: "p9", matricula: null });
    expect(cuerpoAlmacen({ ...f, tipo: "Movil", depositarioId: "p9" })).toMatchObject({ clienteId: null, proveedorId: null, matricula: "1234BBB" });
  });

  it("la ficha vuelve a mandar lo que tenía", () => {
    const { codigo, tipo, direccion, sirveVentas } = cuerpoAlmacen(formularioAlmacenDe(CENTRAL));
    expect({ codigo, tipo, direccion, sirveVentas }).toEqual({ codigo: "CEN", tipo: "Propio", direccion: CENTRAL.direccion, sirveVentas: true });
  });

  it("una ubicación acepta decimales con coma y rechaza lo que no es un número", () => {
    const f = { ...formularioUbicacionDe(null), codigo: "B-1", cargaMaximaKg: "1200,5", ordenPicking: "10" };
    expect(cuerpoUbicacion(f)).toMatchObject({ codigo: "B-1", nombre: "B-1", cargaMaximaKg: 1200.5, ordenPicking: 10, volumenM3: null });
    expect(() => cuerpoUbicacion({ ...f, cargaMaximaKg: "mucho" })).toThrow("La carga máxima no es un número válido.");
    expect(() => cuerpoUbicacion({ ...f, ordenPicking: "1,5" })).toThrow("El orden de recorrido es un número entero.");
    expect(() => cuerpoUbicacion({ ...f, codigo: " " })).toThrow("La ubicación necesita un código.");
  });

  it("una serie manda sus partes y lo que tienen en común", () => {
    expect(cuerpoSerie({ ...formularioSerieVacio(), pasillos: "A-C", huecos: "01-10", tipo: "Picking", ordenDesde: "5" }, true)).toEqual({
      patron: { zona: null, pasillos: "A-C", estanterias: null, alturas: null, huecos: "01-10", separador: "-" },
      comunes: { tipo: "Picking", cargaMaximaKg: null, capacidadPales: null, volumenM3: null, observaciones: null }, ordenDesde: 5, previsualizar: true,
    });
  });
});

describe("Almacenes", () => {
  it("la lista dice cuál es el principal, cuál está bloqueado y esconde los de baja", async () => {
    abrir();
    const fila = (await screen.findByText("Central")).closest("tr")!;
    expect(within(fila).getByText("Principal")).toBeInTheDocument();
    expect(within(screen.getByText("Nave 2").closest("tr")!).getByText("Bloqueado")).toHaveAttribute("title", "obras");
    expect(screen.queryByText("El viejo")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /Incluir los de baja/ }));
    expect(screen.getByText("El viejo")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Buscar almacenes"), { target: { value: "murcia" } });
    expect(screen.queryByText("Nave 2")).toBeNull();
    expect(screen.getByText("Central")).toBeInTheDocument();
  });

  it("da de alta un depósito en un cliente y se queda abierto en sus ubicaciones", async () => {
    datos["/clientes/buscar?texto=fruta&tamanoPagina=12"] = { elementos: [{ id: "cl1", codigo: "C-1", nombre: "Frutas Sol" }], total: 1 };
    post.mockResolvedValue(almacen({ id: "a9", codigo: "DEP", nombre: "Depósito Sol", tipo: "Deposito", clienteId: "cl1", depositario: "Frutas Sol" }));
    abrir();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo almacén" }));
    fireEvent.change(screen.getByLabelText("Código"), { target: { value: "DEP" } });
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Depósito Sol" } });
    fireEvent.change(screen.getByLabelText("Tipo"), { target: { value: "Deposito" } });
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "fruta" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Sol/ }));
    pestana(/Uso/);
    fireEvent.click(screen.getByLabelText("Compartido con el grupo"));
    fireEvent.click(screen.getByRole("button", { name: /Guardar/ }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/almacenes", expect.objectContaining({ codigo: "DEP", tipo: "Deposito", clienteId: "cl1", proveedorId: null, esCompartido: true })));
    expect(await screen.findByText(/la mercancía entra directamente en el almacén/)).toBeInTheDocument();
    expect(screen.getByText("Almacén dado de alta.")).toBeInTheDocument();
  });

  it("sin código no se guarda, y un correo mal escrito lleva a su pestaña", async () => {
    abrir("/almacenes/a1");
    fireEvent.change(await screen.findByLabelText("Código"), { target: { value: " " } });
    fireEvent.click(screen.getByRole("button", { name: /Guardar/ }));
    expect(await screen.findByText("El almacén necesita un código.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Código"), { target: { value: "CEN" } });
    put.mockRejectedValueOnce(new ApiError("El correo no es válido.", 400, "contacto.email_invalido"));
    fireEvent.click(screen.getByRole("button", { name: /Guardar/ }));
    expect(await screen.findByText("El correo no es válido.")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Dirección y contacto" })).toHaveAttribute("aria-selected", "true");
  });

  it("se bloquea diciendo por qué, sin perder lo que se está escribiendo", async () => {
    post.mockResolvedValue({ ...CENTRAL, bloqueado: true, motivoBloqueo: "inventario" });
    abrir("/almacenes/a1");
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Central nuevo" } });
    fireEvent.click(screen.getByRole("button", { name: "Bloquear" }));
    const dialogo = screen.getByRole("dialog", { name: /Bloquear/ });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Bloquear" }));
    expect(await within(dialogo).findByText("Indica el motivo.")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: " inventario " } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Bloquear" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/almacenes/a1/bloquear", { motivo: "inventario" }));
    expect(await screen.findByText(/Bloqueado: inventario/)).toBeInTheDocument();
    expect(screen.getByLabelText("Nombre")).toHaveValue("Central nuevo");
    expect(screen.getByRole("button", { name: "Desbloquear" })).toBeInTheDocument();
  });

  it("si no se puede dar de baja, dice por qué", async () => {
    post.mockRejectedValue(new Error("El almacén Central es el principal: elige otro antes."));
    abrir("/almacenes/a1");
    fireEvent.click(await screen.findByRole("button", { name: "Dar de baja" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    expect(await screen.findByText(/elige otro antes/)).toBeInTheDocument();
  });

  it("se comparte con el grupo desde la pestaña de uso", async () => {
    abrir("/almacenes/a1?pestana=uso");
    fireEvent.click(await screen.findByRole("button", { name: "Compartirlo con el grupo" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Compartir" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/almacenes/a1/compartir", { compartido: true }));
    // La de entrada no ofrece la que está bloqueada.
    expect(within(screen.getByLabelText("Ubicación de entrada")).getAllByRole("option").map((o) => o.textContent)).toEqual(["Ninguna", "A-01"]);
  });

  it("las existencias dicen lo que no se sirve y por qué, y llevan al artículo", async () => {
    abrir("/almacenes/a1?pestana=existencias");
    expect(await screen.findByText("La ubicación A-02 está bloqueada (goteras)")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Tomate"));
    expect(await screen.findByText("Ficha del artículo")).toBeInTheDocument();
  });

  it("quien solo consulta ve la ficha, pero no puede cambiar nada", async () => {
    permisos.sin = "inventario.gestionar";
    abrir("/almacenes/a1?pestana=ubicaciones");
    expect(await screen.findByText("A-01")).toBeInTheDocument();
    for (const boton of [/Guardar/, "Bloquear", "Eliminar", "Crear varias", "+ Nueva ubicación"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
    expect(screen.getByRole("button", { name: "Etiquetas" })).toBeInTheDocument();
  });
});

describe("Ubicaciones del almacén", () => {
  it("enseña lo que hay en cada una y avisa de las que pasan de lo que aguantan", async () => {
    abrir("/almacenes/a1?pestana=ubicaciones");
    const fila = (await screen.findByText("A-01")).closest("tr")!;
    expect(within(fila).getByText("900")).toHaveClass("neg");
    expect(screen.getByText(/Una ubicación pasa/)).toBeInTheDocument();
    expect(within(screen.getByText("A-02").closest("tr")!).getByText("Bloqueada")).toHaveAttribute("title", "goteras");
  });

  it("bloquea varias a la vez con su motivo", async () => {
    post.mockResolvedValue({ ubicaciones: 2 });
    abrir("/almacenes/a1?pestana=ubicaciones");
    fireEvent.click(await screen.findByLabelText("Seleccionar todas las ubicaciones"));
    const barra = screen.getByRole("toolbar", { name: "Con las ubicaciones seleccionadas" });
    fireEvent.click(within(barra).getByRole("button", { name: "Bloquear" }));
    const dialogo = screen.getByRole("dialog", { name: "Bloquear 2 ubicaciones" });
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "obras" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Bloquear" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/ubicaciones/acciones", { ubicaciones: ["u1", "u2"], accion: "Bloquear", motivo: "obras" }));
    expect(await screen.findByText("2 bloqueadas.")).toBeInTheDocument();
    expect(screen.queryByRole("toolbar", { name: "Con las ubicaciones seleccionadas" })).toBeNull();
  });

  it("crea un pasillo entero enseñando antes cuáles salen", async () => {
    post.mockImplementation((_: string, c: { previsualizar: boolean }) => Promise.resolve({ nuevas: ["B-1", "B-2", "B-3"], existentes: ["B-4"], aplicada: !c.previsualizar }));
    abrir("/almacenes/a1?pestana=ubicaciones");
    fireEvent.click(await screen.findByRole("button", { name: "Crear varias" }));
    fireEvent.change(screen.getByLabelText("Pasillos"), { target: { value: "B" } });
    fireEvent.change(screen.getByLabelText("Huecos"), { target: { value: "1-4" } });
    expect(await screen.findByText(/y 1 existente, sin cambios/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Crear 3 ubicaciones" }));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/inventario/almacenes/a1/ubicaciones/serie", expect.objectContaining({ previsualizar: false, patron: expect.objectContaining({ pasillos: "B", huecos: "1-4" }) })));
    expect(await screen.findByText("3 ubicaciones dadas de alta.")).toBeInTheDocument();
  });

  it("cambia una ubicación y enseña lo que hay dentro", async () => {
    datos["/inventario/almacenes/a1/contenido?ubicacionId=u2"] = datos["/inventario/almacenes/a1/contenido"];
    abrir("/almacenes/a1?pestana=ubicaciones");
    fireEvent.click(await screen.findByText("A-02"));
    const dialogo = await screen.findByRole("dialog", { name: "Ubicación A-02" });
    expect(within(dialogo).getByText("Bloqueada: goteras")).toBeInTheDocument();
    expect(await within(dialogo).findByText("Tomate")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Tipo"), { target: { value: "Cuarentena" } });
    expect(within(dialogo).getByText("Existencias no disponibles para servir ni reservar.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/ubicaciones/u2", expect.objectContaining({ codigo: "A-02", nombre: "Fondo", tipo: "Cuarentena" })));
  });

  it("imprime etiquetas de las elegidas y enseña la primera", async () => {
    post.mockResolvedValue({ etiquetas: 2, hojas: 1, avisos: [], muestra: "AAAA" });
    abrir("/almacenes/a1?pestana=ubicaciones");
    fireEvent.click(await screen.findByLabelText("Seleccionar A-01"));
    expect(screen.queryByRole("dialog")).toBeNull();
    fireEvent.click(within(screen.getByRole("toolbar", { name: "Con las ubicaciones seleccionadas" })).getByRole("button", { name: "Etiquetas" }));
    fireEvent.change(await screen.findByLabelText("Copias de cada una"), { target: { value: "2" } });
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/inventario/ubicaciones/etiquetas/muestra", { almacenId: "a1", ubicaciones: ["u1"], formato: "70x37", posicion: 1, copias: 2, conAlmacen: true }));
    expect(await screen.findByAltText("Vista previa de la primera etiqueta")).toBeInTheDocument();
    expect(screen.getByText("2 etiquetas")).toBeInTheDocument();
  });
});

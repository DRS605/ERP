// El diseñador de impresos: la lista, un diseño abierto con su página y sus propiedades, la asignación y dónde se elige con cuál se imprime.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createEvent, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Diseno } from "../lib/disenosImpresos";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, descargar, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), descargar: vi.fn(), permisos: { quitados: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.quitados.includes(p), token: "t", usuario: null, empresa: null } }));

import { OtrosDisenos } from "../components/OtrosDisenos";
import { ApiError } from "../lib/api";
import { aplicacion, DisenosImpresos } from "./DisenosImpresos";

const ID = "0190f3a2-1b2c-7d3e-8f40-123456789abc";
const OTRO = "0190f3a2-1b2c-7d3e-8f40-123456789abd";
const IMAGEN = "0190f3a2-1b2c-7d3e-8f40-1234567800aa";
const asignada = (ambito: "Empresa" | "Serie" | "Cliente", resto: object = {}) => ({ id: `as-${ambito}`, tipo: "Factura", ambito, serieId: ambito === "Serie" ? "s1" : null, serie: ambito === "Serie" ? "FA" : null, clienteId: ambito === "Cliente" ? "c1" : null, cliente: ambito === "Cliente" ? "Bar La Plaza" : null, disenoId: ID, diseno: "Factura con sello", ...resto });
const resumen = (resto: object = {}) => ({ id: ID, tipo: "Factura", nombre: "Factura con sello", correcto: true, version: 3, cambiadoPor: "Dueño Demo", actualizadoEn: "2026-12-25T08:00:00Z", asignaciones: [], ...resto });
const DISENO: Diseno = {
  hoja: {}, traducciones: {},
  cabecera: [{ columnas: [{ elementos: [{ id: "emisor", tipo: "Emisor" }] }, { elementos: [{ id: "titulo", tipo: "Titulo" }] }] }],
  cuerpo: [{ columnas: [{ elementos: [{ id: "lineas", tipo: "Tabla", origen: "Linea", columnas: [{ titulo: "Descripción", valor: "{Linea.Descripcion}" }, { titulo: "", valor: "{Linea.Cantidad}" }] }] }] }, { columnas: [{ elementos: [{ id: "gracias", tipo: "Texto", texto: "Gracias" }] }] }],
  pie: [],
};
const ficha = (datos: object = {}, contenido = DISENO) => ({
  datos: resumen(datos), contenido, reparos: [],
  versiones: [{ numero: 3, nota: "Con el sello", guardadoPor: "Dueño Demo", guardadoEn: "2026-12-25T08:00:00Z" }, { numero: 2, nota: null, guardadoPor: "Dueño Demo", guardadoEn: "2026-12-24T08:00:00Z" }],
});
const campo = (clave: string, nombre: string, formato = "Texto", fila: string | null = null) => ({ campo: { clave, nombre, formato, fila }, grupo: fila ? "Líneas" : "Documento" });
const DEFINICION = {
  tipo: "Factura", elementos: ["Texto", "Imagen", "Tabla", "Totales", "Emisor", "Titulo"], tablas: ["Linea"], estandar: { ...DISENO, cuerpo: DISENO.cuerpo.slice(0, 1) },
  campos: [campo("Numero", "Número"), campo("Total", "Total", "Importe"), campo("Linea.Descripcion", "Descripción", "Texto", "Linea"), campo("Linea.Cantidad", "Cantidad", "Cantidad", "Linea")],
  funciones: [{ nombre: "LETRAS", grupo: "Números", sintaxis: "LETRAS(importe; moneda)", descripcion: "Importe escrito con palabras.", ejemplo: "LETRAS(Total)" }],
  textos: { Gracias: { en: "Thank you", fr: "Merci" } },
};
const SVG = '<svg xmlns="http://www.w3.org/2000/svg" width="595" height="842"><text>FA2026/000001</text></svg>';
/** Cada elemento del diseño, uno debajo de otro. */
const vista = (d: Diseno, reparos: object[] = []) => ({
  paginas: [{ svg: SVG, ancho: 595, alto: 842, zonas: [...d.cabecera, ...d.cuerpo, ...d.pie].flatMap((b) => b.columnas).flatMap((c) => c.elementos).map((e, i) => ({ elementoId: e.id, x: 40, y: 40 + i * 50, ancho: 500, alto: 40 })) }], reparos, esEjemplo: true,
});

function montar(ruta = "/disenos-impresos") {
  const router = createMemoryRouter([{ path: "/disenos-impresos/:id?", element: <DisenosImpresos /> }, { path: "*", element: <p>Otra página</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
/** El diseñador, con la página ya dibujada. */
async function abierto() {
  const router = montar(`/disenos-impresos/${ID}`);
  const pagina = await screen.findByRole("group", { name: "Página 1 de 1" });
  return { router, pagina, elemento: (nombre: string) => within(screen.getByRole("group", { name: /^Página 1/ })).getByRole("button", { name: nombre }) };
}
/** El último diseño que se ha pedido dibujar. */
const dibujado = () => (post.mock.calls.filter(([r]) => r === "/disenos-impresos/vista-previa").slice(-1)[0][1] as { contenido: Diseno }).contenido;
const ids = (d: Diseno) => d.cuerpo.map((b) => b.columnas.map((c) => c.elementos.map((e) => e.id).join(" ")).join("|"));

describe("diseño de impresos", () => {
  let disenos: object[], asignaciones: object[];
  beforeEach(() => {
    vi.clearAllMocks();
    permisos.quitados = [];
    disenos = [resumen()];
    asignaciones = [];
    get.mockImplementation((r: string) => Promise.resolve(
      r === "/disenos-impresos" ? disenos : r === `/disenos-impresos/${ID}` ? ficha() : r === "/disenos-impresos/definicion/Factura" ? DEFINICION : r.startsWith("/disenos-impresos/asignaciones") ? asignaciones
        : r === "/disenos-impresos/imagenes" ? [{ id: IMAGEN, nombre: "Sello", tipo: "image/png", tamano: 49110, ancho: 542, alto: 306, creadoEn: "2026-12-25T08:00:00Z" }]
          : r === "/series" ? [{ id: "s1", prefijo: "FA", nombre: "General", tipoDocumento: "Factura", activa: true }, { id: "s2", prefijo: "PV", nombre: "Pedidos", tipoDocumento: "PedidoVenta", activa: true }]
            : r.startsWith("/facturas/lista") ? { facturas: [{ id: "f1", numeroCompleto: "FA2026/000012", clienteNombre: "Bar La Plaza", fechaEmision: "2026-12-20" }] } : []));
    post.mockImplementation((r: string, c: { contenido: Diseno }) => Promise.resolve(r === "/disenos-impresos/vista-previa" ? vista(c.contenido) : r === "/disenos-impresos/formula" ? { error: null, valores: ["ochocientos cuatro euros"] } : ficha()));
    put.mockImplementation((_r: string, c: { nombre: string; contenido: Diseno }) => Promise.resolve(ficha({ version: 4, nombre: c.nombre }, c.contenido)));
    archivo.mockResolvedValue(new Blob());
    URL.createObjectURL = () => "blob:x";
    URL.revokeObjectURL = () => undefined;
  });

  it("lista los diseños con su aplicación y su estado, y crea uno a partir de otro", async () => {
    disenos = [resumen({ asignaciones: [asignada("Empresa"), asignada("Serie"), asignada("Cliente")] }), resumen({ id: OTRO, tipo: "AlbaranVenta", nombre: "Albarán de cámara", correcto: false })];
    montar();
    const tabla = await screen.findByRole("table");
    expect(within(tabla).getByText("General, Serie FA, 1 más")).toBeInTheDocument();
    expect(within(tabla).getByText("Con errores")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo diseño" }));
    fireEvent.click(screen.getByRole("button", { name: "Crear" }));
    expect(await screen.findByText("El diseño necesita un nombre.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText(/^Nombre/), { target: { value: " Copia " } });
    fireEvent.change(screen.getByLabelText("Diseño de partida"), { target: { value: ID } });
    fireEvent.click(screen.getByRole("button", { name: "Crear" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/disenos-impresos", { tipo: "Factura", nombre: "Copia", copiaDe: ID }));
    expect(await screen.findByRole("region", { name: "Diseño Factura con sello" })).toBeInTheDocument();
  });

  it("importa un diseño y dice por qué no puede con otro fichero", async () => {
    montar();
    const fichero = await screen.findByLabelText("Fichero del diseño");
    const con = (texto: string) => ({ target: { files: [Object.assign(new File([texto], "x.json"), { text: () => Promise.resolve(texto) })] } });
    fireEvent.change(fichero, con("no es json"));
    expect(await screen.findByText("El fichero no contiene un diseño de impreso.")).toBeInTheDocument();
    fireEvent.change(fichero, con('{"tipo":"Factura"}'));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/disenos-impresos/importar", { tipo: "Factura" }));
    expect(await screen.findByText("Diseño «Factura con sello» importado.")).toBeInTheDocument();
  });

  it("se elige un elemento en la página y se cambia en sus propiedades; deshacer lo devuelve", async () => {
    const { elemento } = await abierto();
    fireEvent.click(elemento("Texto: Gracias"));
    fireEvent.change(screen.getByLabelText("Texto"), { target: { value: "Hasta pronto" } });
    expect(screen.getByText("Sin guardar")).toBeInTheDocument();
    await waitFor(() => expect(dibujado().cuerpo[1].columnas[0].elementos[0].texto).toBe("Hasta pronto"));
    fireEvent.click(screen.getByRole("button", { name: "Deshacer" }));
    expect(screen.getByLabelText("Texto")).toHaveValue("Gracias");
    expect(screen.queryByText("Sin guardar")).not.toBeInTheDocument();
    fireEvent.keyDown(document.body, { key: "y", ctrlKey: true });
    expect(screen.getByLabelText("Texto")).toHaveValue("Hasta pronto");
  });

  it("añade del catálogo, mueve y quita con el teclado", async () => {
    const { elemento } = await abierto();
    fireEvent.click(elemento("Texto: Gracias"));
    fireEvent.click(screen.getByRole("button", { name: "Totales" }));
    await waitFor(() => expect(dibujado().cuerpo).toHaveLength(3));
    expect(dibujado().cuerpo[2].columnas[0].elementos[0].tipo).toBe("Totales");
    await waitFor(() => expect(elemento("Totales")).toBeInTheDocument());
    fireEvent.keyDown(elemento("Totales"), { key: "ArrowUp", altKey: true });
    await waitFor(() => expect(dibujado().cuerpo[1].columnas[0].elementos[0].tipo).toBe("Totales"));
    fireEvent.keyDown(elemento("Texto: Gracias"), { key: "Delete" });
    await waitFor(() => expect(dibujado().cuerpo).toHaveLength(2));
    fireEvent.click(screen.getByRole("button", { name: "Número" }));
    await waitFor(() => expect(dibujado().cuerpo[2]?.columnas[0].elementos[0]).toMatchObject({ tipo: "Texto", rotulo: "Número", texto: "{Numero}" }));
  });

  it("arrastra un elemento encima de otro", async () => {
    const { pagina, elemento } = await abierto();
    pagina.getBoundingClientRect = () => ({ left: 0, top: 0, width: 595, height: 842, right: 595, bottom: 842, x: 0, y: 0, toJSON: () => "" });
    const dataTransfer = { setData: vi.fn(), effectAllowed: "" };
    fireEvent.dragStart(elemento("Texto: Gracias"), { dataTransfer });
    // jsdom no lleva las coordenadas al arrastrar.
    const en = (e: Event, x: number, y: number) => fireEvent(pagina, Object.defineProperties(e, { clientX: { value: x }, clientY: { value: y } }));
    en(createEvent.dragOver(pagina, { dataTransfer }), 300, 145);
    expect(pagina.querySelector(".raya-caida")).not.toBeNull();
    en(createEvent.drop(pagina, { dataTransfer }), 300, 145);
    await waitFor(() => expect(ids(dibujado())).toEqual(["gracias lineas"]));
    expect(pagina.querySelector(".raya-caida")).toBeNull();
  });

  it("al añadir una imagen se abre la galería", async () => {
    await abierto();
    fireEvent.click(screen.getByRole("button", { name: "Imagen" }));
    const galeria = await screen.findByRole("dialog", { name: "Imágenes" });
    fireEvent.click(within(galeria).getByRole("button", { name: "Sello" }));
    await waitFor(() => expect(dibujado().cuerpo[2].columnas[0].elementos[0]).toMatchObject({ tipo: "Imagen", imagenId: IMAGEN }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("el editor de fórmulas pone campos y funciones y enseña el resultado", async () => {
    const { elemento } = await abierto();
    fireEvent.click(elemento("Texto: Gracias"));
    fireEvent.click(screen.getByRole("button", { name: "Editor de fórmulas: Texto" }));
    const editor = screen.getByRole("dialog", { name: "Texto" });
    const zona = within(editor).getByLabelText<HTMLTextAreaElement>("Texto");
    fireEvent.change(zona, { target: { value: "" } });
    fireEvent.click(within(editor).getByRole("button", { name: "Funciones" }));
    fireEvent.click(within(editor).getByRole("button", { name: /^LETRAS/ }));
    expect(zona).toHaveValue("{LETRAS()}");
    await waitFor(() => expect(zona.selectionStart).toBe(8));
    fireEvent.click(within(editor).getByRole("button", { name: "Campos" }));
    fireEvent.click(within(editor).getByRole("button", { name: /^Total/ }));
    expect(zona).toHaveValue("{LETRAS(Total)}");
    expect(await within(editor).findByText("ochocientos cuatro euros")).toBeInTheDocument();
    fireEvent.click(within(editor).getByRole("button", { name: "Aceptar" }));
    await waitFor(() => expect(screen.getByLabelText("Texto")).toHaveValue("{LETRAS(Total)}"));
  });

  it("las columnas de una tabla se ordenan, se quitan y llevan el nombre de su campo", async () => {
    const { elemento } = await abierto();
    fireEvent.click(elemento("Tabla: Líneas"));
    const columnas = screen.getByRole("heading", { name: "Columnas" }).parentElement!;
    expect(within(columnas).getByRole("button", { name: "Cantidad" })).toBeInTheDocument();
    fireEvent.click(within(columnas).getByRole("button", { name: "Subir Cantidad" }));
    await waitFor(() => expect(dibujado().cuerpo[0].columnas[0].elementos[0].columnas?.map((c) => c.valor)).toEqual(["{Linea.Cantidad}", "{Linea.Descripcion}"]));
  });

  it("guarda la versión siguiente, y si otra persona lo ha guardado antes no pierde los cambios", async () => {
    const { elemento } = await abierto();
    expect(screen.getByRole("button", { name: /^Guardar/ })).toBeDisabled();
    fireEvent.click(elemento("Texto: Gracias"));
    fireEvent.change(screen.getByLabelText("Texto"), { target: { value: "Hasta pronto" } });
    put.mockRejectedValueOnce(new ApiError("Otra persona ha guardado este diseño.", 409, "diseno.cambiado"));
    fireEvent.keyDown(window, { key: "s", ctrlKey: true });
    expect(await screen.findByRole("alert")).toHaveTextContent("Otra persona ha guardado este diseño. Los cambios de esta pantalla se pueden conservar con «Guardar como diseño nuevo».");
    expect(screen.getByLabelText("Texto")).toHaveValue("Hasta pronto");
    fireEvent.click(screen.getByRole("button", { name: /^Guardar/ }));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith(`/disenos-impresos/${ID}`, expect.objectContaining({ nombre: "Factura con sello", version: 3, nota: null })));
    expect(await screen.findByText("· Versión 4")).toBeInTheDocument();
    expect(screen.queryByText("Sin guardar")).not.toBeInTheDocument();
  });

  it("lo pendiente de corregir se lista y lleva al elemento", async () => {
    post.mockImplementation((_r: string, c: { contenido: Diseno }) => Promise.resolve(vista(c.contenido, [{ elementoId: "gracias", mensaje: "No existe el campo «X».", impide: true, sinDibujo: false }])));
    const { elemento } = await abierto();
    const reparos = screen.getByRole("list", { name: "Revisión del diseño" });
    expect(reparos).toHaveTextContent("No existe el campo «X».");
    fireEvent.click(within(reparos).getByRole("button", { name: "Texto: Gracias" }));
    expect(elemento("Texto: Gracias")).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("heading", { name: "Texto: Gracias" })).toBeInTheDocument();
  });

  it("se ve con un documento de la empresa y en otro idioma", async () => {
    await abierto();
    fireEvent.click(screen.getByRole("button", { name: "Datos de ejemplo" }));
    fireEvent.click(await screen.findByRole("button", { name: /FA2026\/000012/ }));
    fireEvent.change(screen.getByLabelText("Idioma"), { target: { value: "en" } });
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/disenos-impresos/vista-previa", expect.objectContaining({ documentoId: "f1", idioma: "en" })));
    fireEvent.click(screen.getByRole("button", { name: "PDF" }));
    await waitFor(() => expect(descargar).toHaveBeenCalledWith("/disenos-impresos/pdf", "Factura con sello.pdf", expect.objectContaining({ documentoId: "f1", idioma: "en" })));
  });

  it("traduce los textos propios, con la traducción estándar a la vista", async () => {
    await abierto();
    fireEvent.click(screen.getByRole("button", { name: "Más acciones" }));
    fireEvent.click(screen.getByRole("menuitem", { name: "Traducciones" }));
    const dialogo = screen.getByRole("dialog", { name: "Traducciones" });
    expect(within(dialogo).getByText("Thank you")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Inglés: Gracias"), { target: { value: "Many thanks" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Aceptar" }));
    await waitFor(() => expect(dibujado().traducciones).toEqual({ Gracias: { en: "Many thanks" } }));
  });

  it("recupera una versión anterior", async () => {
    await abierto();
    fireEvent.click(screen.getByRole("button", { name: "Más acciones" }));
    fireEvent.click(screen.getByRole("menuitem", { name: "Versiones" }));
    fireEvent.click(screen.getByRole("button", { name: "Recuperar la versión 2" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Recuperar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith(`/disenos-impresos/${ID}/versiones/2/recuperar`));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("con cambios sin guardar pregunta antes de cerrar", async () => {
    const { router, elemento } = await abierto();
    fireEvent.click(elemento("Texto: Gracias"));
    fireEvent.click(screen.getByRole("button", { name: "Quitar" }));
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    const pregunta = screen.getByRole("alertdialog");
    fireEvent.click(within(pregunta).getByRole("button", { name: "Cancelar" }));
    expect(router.state.location.pathname).toBe(`/disenos-impresos/${ID}`);
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getAllByRole("button").find((b) => b.textContent !== "Cancelar")!);
    await waitFor(() => expect(router.state.location.pathname).toBe("/disenos-impresos"));
  });

  it("asigna el diseño a la empresa y a una serie, y retira la asignación de un cliente", async () => {
    asignaciones = [asignada("Cliente")];
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Asignación" }));
    fireEvent.change(await screen.findByLabelText("Facturas"), { target: { value: ID } });
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: null, clienteId: null, proveedorId: null, disenoId: ID, quitar: false }));
    fireEvent.change(screen.getByLabelText("Diseño"), { target: { value: "estandar" } });
    expect(within(screen.getByLabelText("Serie")).getAllByRole("option").map((o) => o.textContent)).toHaveLength(2);
    fireEvent.change(screen.getByLabelText("Serie"), { target: { value: "s1" } });
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: "s1", clienteId: null, proveedorId: null, disenoId: null, quitar: false }));
    fireEvent.click(screen.getByRole("button", { name: "Quitar la asignación de Bar La Plaza" }));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/disenos-impresos/asignaciones", { tipo: "Factura", serieId: null, clienteId: "c1", proveedorId: null, disenoId: null, quitar: true }));
  });

  it("los de compra se asignan por proveedor", async () => {
    disenos = [resumen({ tipo: "PedidoCompra", nombre: "Sin precios" })];
    get.mockImplementation((r: string) => Promise.resolve(r === "/disenos-impresos" ? disenos : r.startsWith("/proveedores/buscar") ? { elementos: [{ id: "p1", codigo: "400012", nombre: "Semillas del Sur" }] }
      : r === "/disenos-impresos/asignaciones" ? [{ ...asignada("Empresa"), id: "as-p", tipo: "PedidoCompra", ambito: "Proveedor", proveedorId: "p2", proveedor: "Plásticos Marín", disenoId: null }] : []));
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Asignación" }));
    expect(await screen.findByRole("button", { name: "Plásticos Marín" })).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Documento"), { target: { value: "PedidoCompra" } });
    fireEvent.change(screen.getByLabelText("Diseño"), { target: { value: ID } });
    expect(within(screen.getByLabelText("Ámbito")).getAllByRole("option").map((o) => o.textContent)).toEqual(["Serie", "Proveedor"]);
    fireEvent.change(screen.getByLabelText("Ámbito"), { target: { value: "Proveedor" } });
    fireEvent.change(screen.getByLabelText("Proveedor"), { target: { value: "semi" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: "400012 Semillas del Sur" }));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/disenos-impresos/asignaciones", { tipo: "PedidoCompra", serieId: null, clienteId: null, proveedorId: "p1", disenoId: ID, quitar: false }));
  });

  it("sin permiso solo se ve la lista", async () => {
    permisos.quitados = ["impreso.disenar"];
    montar();
    expect(await screen.findByText("Factura con sello")).toBeInTheDocument();
    for (const n of ["+ Nuevo diseño", "Importar", "Asignación"]) expect(screen.queryByRole("button", { name: n })).not.toBeInTheDocument();
  });

  it("la aplicación de un diseño se resume en una celda", () => {
    expect(aplicacion([])).toBe("");
    expect(aplicacion([asignada("Serie") as never])).toBe("Serie FA");
  });
});

describe("imprimir con otro diseño", () => {
  const elegir = vi.fn();
  beforeEach(() => { vi.clearAllMocks(); permisos.quitados = []; });

  it("ofrece el estándar y los de ese documento que están correctos", async () => {
    get.mockResolvedValue([resumen(), resumen({ id: OTRO, nombre: "A medias", correcto: false }), resumen({ id: "p", tipo: "Presupuesto", nombre: "Oferta" })]);
    render(<OtrosDisenos tipo="Factura" onElegir={elegir} />);
    fireEvent.click(await screen.findByRole("button", { name: "Imprimir con otro diseño" }));
    expect(screen.getAllByRole("menuitem").map((o) => o.textContent)).toEqual(["Estándar", "Factura con sello"]);
    fireEvent.click(screen.getByRole("menuitem", { name: "Factura con sello" }));
    expect(elegir).toHaveBeenCalledWith(ID);
  });

  it("sin diseños propios, o sin poder verlos, no sale", async () => {
    get.mockRejectedValue(new Error("403"));
    const { container } = render(<OtrosDisenos tipo="Factura" onElegir={elegir} />);
    await waitFor(() => expect(get).toHaveBeenCalled());
    expect(container).toBeEmptyDOMElement();
  });
});

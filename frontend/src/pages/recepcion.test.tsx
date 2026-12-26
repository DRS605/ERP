// El buzón de facturas: la lista de lo recibido, su registro con el documento a la vista, y la cuenta de correo de la que llega.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.sin.includes(p), token: "t", usuario: null, empresa: null } }));

import { tipoParaAbrir } from "../components/Adjuntos";
import { facturaCompra, facturaCompraEnLista, lineaFacturaCompra, lineaParaFactura, lineasParaFactura, paraFacturaCompra } from "../lib/facturasCompra.fixture";
import { buzonDeCorreo, facturaLeida, propuestaRecibida, recibida } from "../lib/facturasRecibidas.fixture";
import type { PropuestaRecibida, Recibida } from "../lib/facturasRecibidas";
import { Recepcion } from "./Recepcion";

const NORTE = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Cartonajes Norte SL", regimenIva: "General", codigoIvaDefecto: null, divisa: null, porcentajeIrpfDefecto: 0 };
const [UNA, OTRA] = [recibida("r1"), recibida("r2", { numeroFactura: "F-119", origen: "Manual", remitenteCorreo: null, asuntoCorreo: null, recibidaPor: "Ana" })];
let datos: Record<string, unknown>;
function montar(ruta = "/recepcion", documentos: Recibida[] = [UNA, OTRA], mas: Record<string, unknown> = {}) {
  datos = {
    "/recepcion/facturas/lista": { facturas: documentos, hayMas: false, pendientes: documentos.length }, "/recepcion/buzon": { buzon: buzonDeCorreo() }, "/recepcion/buzon/responsables": [{ id: "u1", nombre: "Ana" }],
    ...Object.fromEntries(documentos.flatMap((r) => [[`/recepcion/facturas/${r.id}`, r], [`/recepcion/facturas/${r.id}/propuesta`, propuestaRecibida(r)]])),
    "/proveedores/pr4": NORTE, "/compras/facturas/nueva": paraFacturaCompra(), "/empresas/actual": { regimenIva: "General" }, "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }],
    "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true }], "/divisas": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", ultimo: null }], ...mas,
  };
  const router = createMemoryRouter([{ path: "/recepcion/:id?", element: <Recepcion /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = [];
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/compras/facturas/calcular" ? { factura: facturaCompra({ lineas: [lineaFacturaCompra("c0", "Cajas")] }), avisos: [] } : r.endsWith("/registrar") ? facturaCompra({ numeroCompleto: "FC2026/00031" }) : {}));
  archivo.mockResolvedValue(new Blob(["%PDF"]));
  URL.createObjectURL = vi.fn(() => "blob:documento");
  URL.revokeObjectURL = vi.fn();
});
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const valor = (etiqueta: string) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;
const mandado = (f: typeof post, ruta: string) => f.mock.calls.filter(([r]) => r === ruta).slice(-1)[0]?.[1] as Record<string, unknown> & { lineas: Record<string, unknown>[] };
const pedidas = () => get.mock.calls.map(([r]) => r as string).filter((r) => r.startsWith("/recepcion/facturas/lista"));
const dialogo = () => within(screen.getByRole("dialog"));

describe("Lista del buzón", () => {
  it("se abre con lo pendiente, dice de dónde viene y filtra en el servidor", async () => {
    montar("/recepcion", [recibida("r1", { proveedorId: null }), OTRA]);
    expect(await screen.findByText("facturas@norte.es")).toBeInTheDocument();
    expect(screen.getByText("Sin ficha")).toBeInTheDocument();
    expect(screen.getByText("Ana")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Pendientes (2)" })).toBeInTheDocument();
    expect(pedidas()).toEqual(["/recepcion/facturas/lista?situacion=Pendiente"]);
    fireEvent.change(screen.getByLabelText("Situación"), { target: { value: "" } });
    fireEvent.change(screen.getByLabelText("Buscar documentos"), { target: { value: "F-1" } });
    await waitFor(() => expect(pedidas().slice(-1)[0]).toBe("/recepcion/facturas/lista?texto=F-1"));
  });

  it("sube varias facturas y dice cuáles no se han podido subir", async () => {
    post.mockImplementation((_: string, c: { nombreArchivo: string }) => (c.nombreArchivo === "b.pdf" ? Promise.reject(new Error("La factura F-9 ya está en el buzón.")) : Promise.resolve({})));
    montar();
    await screen.findByText("Ana");
    fireEvent.change(screen.getByLabelText("Seleccionar facturas"), { target: { files: [new File(["%PDF"], "a.pdf", { type: "application/pdf" }), new File(["%PDF"], "b.pdf", { type: "application/pdf" })] } });
    expect(await screen.findByText("b.pdf: La factura F-9 ya está en el buzón.")).toBeInTheDocument();
    expect(post.mock.calls.map(([r, c]) => [r, c.nombreArchivo])).toEqual([["/recepcion/facturas", "a.pdf"], ["/recepcion/facturas", "b.pdf"]]);
    expect(screen.getByText("Documento subido.")).toBeInTheDocument();
  });

  it("revisa el buzón de correo", async () => {
    post.mockResolvedValue({ correos: 4, altas: 2, repetidas: 1, noAdmitidos: ["catalogo.zip: formato no admitido"] });
    montar();
    await waitFor(() => screen.getByRole("button", { name: "Revisar buzón" }));
    pulsar("Revisar buzón");
    expect(await screen.findByText("2 facturas nuevas. 1 documento ya estaba en el buzón.")).toBeInTheDocument();
    expect(screen.getByText("catalogo.zip: formato no admitido")).toBeInTheDocument();
  });

  it("sin permiso de gestión no se sube ni se revisa, y sin el de ajustes no se configura", async () => {
    permisos.sin = ["recepcion.gestionar", "empresa.ajustes"];
    montar();
    await screen.findByText("Ana");
    ["Subir facturas", "Revisar buzón", "Buzón de correo"].forEach((n) => expect(screen.queryByRole("button", { name: n })).toBeNull());
  });
});

describe("Registro de un documento recibido", () => {
  const abierto = async (mas: Partial<PropuestaRecibida> = {}, r: Recibida = UNA, otras: Record<string, unknown> = {}) => {
    const router = montar(`/recepcion/${r.id}`, r.id === "r1" ? [r, OTRA] : [r], { [`/recepcion/facturas/${r.id}/propuesta`]: propuestaRecibida(r, mas), ...otras });
    await screen.findByRole("heading", { name: `Factura recibida ${r.numeroFactura}` });
    return router;
  };

  it("propone la factura con lo leído, avisa de lo que no coincide y la registra; después abre la siguiente", async () => {
    const router = await abierto({
      avisos: ["Una línea no se factura como se recibió."], vencimientos: [{ fecha: "2027-01-20", importe: 145.2 }],
      diferencias: [{ descripcion: "Cajas", documento: "AC2026/00001", unidad: null, cantidadDocumento: 8, cantidadFactura: 10, precioDocumento: 12, precioFactura: 12 }],
    });
    expect(await screen.findByText("Una línea no se factura como se recibió.")).toBeInTheDocument();
    expect([valor("Nº de factura del proveedor"), valor("Fecha de la factura"), valor("Total de la factura")]).toEqual(["F-118", "2026-12-20", "145.2"]);
    expect(within(screen.getByRole("table", { name: "Diferencias con los albaranes y pedidos" })).getByText("10")).toHaveClass("mal");
    expect(within(screen.getByRole("complementary", { name: "Documento recibido" })).getByText("Factura electrónica (UBL)")).toBeInTheDocument();
    pulsar(/Registrar factura/);
    await waitFor(() => expect(mandado(post, "/recepcion/facturas/r1/registrar")).toMatchObject({
      proveedorId: "pr4", numeroFacturaProveedor: "F-118", fechaFactura: "2026-12-20", totalFactura: 145.2, vencimientos: [{ fecha: "2027-01-20", importe: 145.2 }], lineas: [{ descripcion: "Cajas", cantidad: 10, precioUnitario: 12, lineaAlbaranId: "la1" }],
    }));
    expect(await screen.findByText("Factura FC2026/00031 registrada.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/recepcion/r2"));
  });

  it("a quien no tiene ficha se le da de alta con sus datos y se vuelve a proponer con ella", async () => {
    const sin = recibida("r1", { proveedorId: null, proveedorTexto: null });
    await abierto({
      lineas: lineasParaFactura([lineaParaFactura("Factura F-118", "", { cantidad: 1, precioUnitario: 120, importe: 120 })]),
      proveedor: { nombre: "Elevadores Levante SL", nifFiscal: "B46551040", nifIva: null, calle: "Calle 7", codigoPostal: "46988", poblacion: "Paterna", provincia: "Valencia", pais: "ES", email: null, telefono: null, divisa: null, regimenIva: "General", iban: "ES9121000418450200051332" },
    }, sin);
    await waitFor(() => screen.getByRole("button", { name: "Nuevo proveedor" }));
    pulsar("Nuevo proveedor");
    expect([valor("Razón social"), valor("NIF"), valor("Cuenta bancaria (IBAN)")]).toEqual(["Elevadores Levante SL", "B46551040", "ES9121000418450200051332"]);
    post.mockImplementationOnce(() => Promise.resolve({ id: "pr4" }));
    fireEvent.change(dialogo().getByLabelText("Teléfono"), { target: { value: "961 340 228" } });
    fireEvent.click(dialogo().getByRole("button", { name: "Crear proveedor" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/proveedores", expect.objectContaining({ nombre: "Elevadores Levante SL", nifFiscal: "B46551040", poblacion: "Paterna", telefono: "961 340 228", email: null, regimenIva: "General" })));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/recepcion/facturas/r1/propuesta?proveedorId=pr4"));
  });

  it("si ya está registrada se vincula a ella", async () => {
    const registrada = facturaCompraEnLista(facturaCompra({ id: "g7" }), { numero: "FC2026/00007", numeroProveedor: "F-118" });
    const router = await abierto({ registrada: { id: "g7", numeroCompleto: "FC2026/00007" }, avisos: ["La factura F-118 ya está registrada: FC2026/00007, del 20/12/2026."] }, UNA, { "/compras/facturas": { facturas: [registrada], hayMas: false } });
    await screen.findByText(/ya está registrada/);
    pulsar("Vincular a factura");
    expect(await dialogo().findByRole("radio", { name: "Factura FC2026/00007" })).toBeChecked();
    post.mockImplementationOnce(() => Promise.resolve({ numeroCompleto: "FC2026/00007" }));
    fireEvent.click(dialogo().getByRole("button", { name: "Vincular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/recepcion/facturas/r1/vincular", { gastoId: "g7" }));
    expect(await screen.findByText("Documento vinculado a la factura FC2026/00007.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/recepcion/r2"));
  });

  it("se rechaza con su motivo; el último devuelve a la lista", async () => {
    const router = await abierto({}, OTRA);
    pulsar("Rechazar");
    fireEvent.change(dialogo().getByLabelText("Motivo"), { target: { value: "Es de otra empresa" } });
    fireEvent.click(dialogo().getByRole("button", { name: "Rechazar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/recepcion/facturas/r2/rechazar", { motivo: "Es de otra empresa" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/recepcion"));
  });

  it("una rechazada se consulta con su motivo y puede volver a pendiente", async () => {
    const rechazada = recibida("r2", { estado: "Rechazada", motivoRechazo: "Duplicada", resueltaPor: "Luis", resueltaEn: "2026-12-22T08:00:00Z" });
    await abierto({}, rechazada);
    expect(screen.getByText("Duplicada")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Registrar factura/ })).toBeNull();
    post.mockResolvedValueOnce({ ...rechazada, estado: "Recibida", motivoRechazo: null });
    pulsar("Volver a pendiente");
    expect(await screen.findByRole("button", { name: /Registrar factura/ })).toBeInTheDocument();
  });

  it("quien no puede registrar solo lo consulta", async () => {
    permisos.sin = ["recepcion.contabilizar"];
    await abierto();
    expect(screen.getByText("Factura de diciembre")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Registrar factura/ })).toBeNull();
    expect(get.mock.calls.some(([r]) => String(r).includes("/propuesta"))).toBe(false);
  });

  it("de una factura electrónica con su PDF se ve el PDF", async () => {
    permisos.sin = ["recepcion.contabilizar"];
    await abierto({}, recibida("r1", { archivos: [{ id: "a1", nombre: "f118.pdf", tipo: "application/pdf", tamano: 900 }], leida: facturaLeida() }));
    await waitFor(() => expect(document.querySelector("iframe")?.getAttribute("src")).toMatch(/^blob:/));
    expect(archivo).toHaveBeenCalledWith("/recepcion/facturas/r1/archivos/a1");
    pulsar("r1.xml");
    await waitFor(() => expect(document.querySelector("iframe")).toBeNull());
    expect(within(screen.getByRole("complementary", { name: "Documento recibido" })).getByText("Factura electrónica (UBL)")).toBeInTheDocument();
  });

  it("donde no cabe al lado, el documento va en su pestaña", async () => {
    vi.stubGlobal("matchMedia", (q: string) => ({ matches: q.includes("max-width"), media: q, addEventListener: () => {}, removeEventListener: () => {} }));
    try {
      await abierto();
      expect(screen.queryByRole("complementary", { name: "Documento recibido" })).toBeNull();
      fireEvent.click(screen.getByRole("tab", { name: "Documento recibido" }));
      expect(screen.getByText("Factura electrónica (UBL)")).toBeInTheDocument();
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it("lo que no es un PDF ni una imagen no se abre nunca como página", () => {
    expect(["application/pdf", "image/png", "application/xml", "text/html", "image/svg+xml"].map(tipoParaAbrir)).toEqual(["application/pdf", "image/png", "text/plain;charset=utf-8", "text/plain;charset=utf-8", "text/plain;charset=utf-8"]);
  });
});

describe("Buzón de correo", () => {
  const configurar = async (buzon = buzonDeCorreo() as ReturnType<typeof buzonDeCorreo> | null) => {
    montar("/recepcion", [UNA], { "/recepcion/buzon": { buzon } });
    const nombre = buzon ? "Buzón de correo" : "Configurar buzón de correo";
    await waitFor(() => screen.getByRole("button", { name: nombre }));
    pulsar(nombre);
  };

  it("se prueba la conexión y se guarda sin repetir la contraseña", async () => {
    await configurar();
    expect([valor("Servidor IMAP"), valor("Puerto"), valor("Contraseña nueva")]).toEqual(["imap.empresa.es", "993", ""]);
    fireEvent.change(screen.getByLabelText("Seguridad"), { target: { value: "StartTls" } });
    expect(valor("Puerto")).toBe("143");
    post.mockResolvedValueOnce({ correos: 1 });
    pulsar("Probar conexión");
    expect(await screen.findByText("Conexión correcta. 1 correo en la carpeta.")).toHaveClass("bien");
    post.mockRejectedValueOnce(new Error("Usuario o contraseña incorrectos."));
    pulsar("Probar conexión");
    expect(await screen.findByText("Usuario o contraseña incorrectos.")).toHaveClass("mal");
    put.mockResolvedValue(buzonDeCorreo({ seguridad: "StartTls", puerto: 143 }));
    fireEvent.click(dialogo().getByRole("button", { name: /Guardar/ }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/recepcion/buzon", { servidor: "imap.empresa.es", puerto: 143, seguridad: "StartTls", usuario: "facturas@empresa.es", clave: null, carpeta: "INBOX", carpetaProcesados: null, intervaloMinutos: 15, activo: true, responsableId: null }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("uno nuevo no se puede eliminar, y el que hay, sí", async () => {
    await configurar(null);
    expect(screen.queryByRole("button", { name: "Eliminar buzón" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Revisar buzón" })).toBeNull();
  });

  it("al eliminarlo deja de poder revisarse", async () => {
    await configurar();
    del.mockResolvedValue(undefined);
    pulsar("Eliminar buzón");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/recepcion/buzon"));
    expect(await screen.findByRole("button", { name: "Configurar buzón de correo" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Revisar buzón" })).toBeNull();
  });
});

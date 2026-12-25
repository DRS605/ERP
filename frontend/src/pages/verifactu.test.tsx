// V5c: la remisión de los registros de facturación a la AEAT: la lista, cada registro con su respuesta y su subsanación, el certificado y el entorno, y el aviso permanente.
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, descargar, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), descargar: vi.fn(), permisos: { quitados: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.quitados.includes(p), token: "t", usuario: null, empresa: null } }));

import { AvisoVerifactu } from "../components/AvisoVerifactu";
import { ProveedorToast } from "../lib/toast";
import { clavesPropuestas, mensajeRemision, nombreRegistro, type Declaracion, type RegistroDetalle, type RegistroVerifactu, type SituacionVerifactu } from "../lib/verifactu";
import { Verifactu } from "./Verifactu";

const registro = (mas: Partial<RegistroVerifactu> = {}): RegistroVerifactu => ({
  id: "r1", orden: 1, clase: "Alta", facturaId: "f1", numero: "FA2026/000001", fecha: "2026-12-01", cliente: "Bar La Plaza SL", tipoFactura: "F1", cuota: 21, importe: 121, generadoEn: "2026-12-01T10:00:00+01:00",
  estado: "Aceptado", entorno: "Produccion", correccion: false, codigoError: null, descripcionError: null, envioId: "e1", contestadoEn: "2026-12-01T10:01:00+01:00", intentos: 1, ultimo: true, revisadoEn: null, revisadoPor: null, requiereAtencion: false, ...mas,
});
const RECHAZADO = registro({ id: "r2", orden: 2, numero: "FA2026/000002", estado: "Rechazado", codigoError: 1237, descripcionError: "El valor del campo CalificacionOperacion no es correcto.", requiereAtencion: true });
const declarado: Declaracion = {
  descripcion: "Naranjas", destinatario: "Bar La Plaza SL", identificacion: "B12345674", noCensado: false,
  desglose: [
    { impuesto: "01", claveRegimen: "01", calificacion: "S1", base: 100, tipo: 21, cuota: 21, tipoRecargo: null, cuotaRecargo: null },
    { impuesto: "01", claveRegimen: "01", calificacion: "E1", base: 50, tipo: null, cuota: null, tipoRecargo: null, cuotaRecargo: null },
  ],
};
const detalle = (r: RegistroVerifactu, mas: Partial<RegistroDetalle> = {}): RegistroDetalle => ({ registro: r, numeroAnterior: null, huellaAnterior: null, huella: "AB".repeat(32), huellaCorrecta: true, csv: "A-123", declarado, actual: null, corregible: true, ...mas });
const CERTIFICADO = {
  titular: "12345678Z ANA PRUEBA (R: B44531218)", nif: "B44531218", emisor: "AC FNMT", desde: "2026-01-01T00:00:00Z", hasta: "2028-01-01T00:00:00Z", deSello: false, cargadoEn: "2026-11-01T10:00:00Z", deOtro: false, caducado: false, porCaducar: false,
};
const SITUACION: SituacionVerifactu = {
  modalidad: "Verifactu", entorno: "Pruebas", certificado: CERTIFICADO, representanteNif: null, representanteNombre: null, responsableId: "u1", enProduccionDesde: null, finRemision: null, finProximo: "2026-12-31",
  registros: 12, pendientes: 3, primeroPendiente: "2026-12-01T10:00:00Z", rechazados: 1, conErrores: 2, ultimoEnvio: "2026-12-01T09:00:00Z", proximoEnvio: null, incidenciaDesde: null, incidencia: null,
  sistema: { fabricante: "Map Technology", nif: "B98765431", nombre: "Core Evolution", codigo: "CE", version: "1.0.0", instalacion: "abc", completo: true },
};
const ENVIO = {
  id: "e1", entorno: "Produccion", estado: "ParcialmenteCorrecto", iniciadoEn: "2026-12-01T10:01:00Z", terminadoEn: "2026-12-01T10:01:02Z", registros: 2, primerOrden: 1, ultimoOrden: 2, incidencia: true, aceptados: 1, conErrores: 0, rechazados: 1,
  csv: "A-123", presentadoEn: null, codigo: null, mensaje: null,
};
const CLAVES = { regimenes: [{ codigo: "01", nombre: "General" }, { codigo: "02", nombre: "Exportación" }], regimenesIgic: [], calificaciones: [{ codigo: "S1", nombre: "Sujeta" }, { codigo: "E1", nombre: "Exenta art. 20" }, { codigo: "N1", nombre: "No sujeta" }] };

let respuestas: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, del, descargar].forEach((f) => f.mockReset());
  permisos.quitados = [];
  respuestas = {
    "/verifactu": SITUACION, "/verifactu/registros": { registros: [RECHAZADO, registro()], hayMas: false }, "/verifactu/registros/r1": detalle(registro()), "/verifactu/registros/r2": detalle(RECHAZADO),
    "/verifactu/registros/r3": detalle(registro({ id: "r3", orden: 3, estado: "Pendiente", correccion: true }), { corregible: false }),
    "/verifactu/envios": { envios: [ENVIO] }, "/tipos-iva/claves": CLAVES, "/usuarios": [{ usuarioId: "u1", nombre: "Ana", estado: "Activa" }, { usuarioId: "u2", nombre: "Luis", estado: "Activa" }, { usuarioId: "u3", nombre: "Eva", estado: "Baja" }],
  };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]]));
  put.mockImplementation(async (r: string, c: { finRemision?: boolean }) => (r === "/verifactu/configuracion" ? { ...SITUACION, ...c, finRemision: c.finRemision ? "2026-12-31" : null } : {}));
  post.mockResolvedValue({});
  descargar.mockResolvedValue(undefined);
});
afterEach(() => vi.useRealTimers());

function montar(ruta = "/verifactu") {
  const router = createMemoryRouter([{ path: "/verifactu/:id?", element: <Verifactu /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const pulsar = async (name: string | RegExp) => fireEvent.click(await screen.findByRole("button", { name }));

describe("Registros", () => {
  it("la lista enseña la respuesta de la AEAT y se filtra en el servidor", async () => {
    const router = montar("/verifactu?situacion=PorCorregir");
    const fila = (await screen.findByText("FA2026/000002")).closest("tr")!;
    expect(within(fila).getByText("Rechazado")).toHaveClass("err");
    expect(fila).toHaveTextContent("1237 · El valor del campo CalificacionOperacion no es correcto.");
    expect(get).toHaveBeenCalledWith("/verifactu/registros?situacion=PorCorregir");
    const cifras = screen.getByLabelText("Situación de la remisión");
    expect(cifras).toHaveTextContent("Pendientes3");
    expect(cifras).toHaveTextContent("Por corregir31 rechazado · 2 con errores");

    fireEvent.change(screen.getByLabelText("Situación"), { target: { value: "" } });
    fireEvent.change(screen.getByLabelText("Buscar registros"), { target: { value: "plaza" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/verifactu/registros?texto=plaza"));
    await waitFor(() => expect(router.state.location.search).toBe("?texto=plaza"));
  });

  it("remitir ahora dice cuántos y con qué resultado", async () => {
    post.mockResolvedValue({ envioId: "e2", registros: 3, aceptados: 2, conErrores: 0, rechazados: 1, pendientes: 0, proximo: null, motivo: null });
    montar();
    await pulsar("Remitir ahora");
    expect(await screen.findByText("3 registros remitidos, 1 rechazado.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/verifactu/envios", {});
    expect(mensajeRemision({ envioId: null, registros: 0, aceptados: 0, conErrores: 0, rechazados: 0, pendientes: 0, proximo: null, motivo: null }).texto).toBe("Sin registros pendientes.");
  });

  it("sin nada pendiente o sin permiso no se remite", async () => {
    respuestas["/verifactu"] = { ...SITUACION, pendientes: 0 };
    montar();
    await waitFor(() => expect(boton("Remitir ahora")).toBeDisabled());
  });

  it("una incidencia se ve arriba con el próximo intento", async () => {
    respuestas["/verifactu"] = { ...SITUACION, incidencia: "No se puede conectar con la AEAT.", incidenciaDesde: "2026-12-01T10:00:00Z", proximoEnvio: "2026-12-01T11:00:00Z" };
    permisos.quitados = ["factura.emitir"];
    montar();
    expect(await screen.findByRole("alert")).toHaveTextContent(/Remisión detenida desde el .* No se puede conectar con la AEAT\. Próximo intento: /);
    expect(screen.queryByRole("button", { name: "Remitir ahora" })).toBeNull();
  });

  it("de un envío se pasa a sus registros y se descarga la respuesta", async () => {
    montar("/verifactu?vista=envios");
    await pulsar("Respuesta");
    expect(descargar).toHaveBeenCalledWith("/verifactu/envios/e1/respuesta", "respuesta-aeat-e1.xml");
    expect(screen.getByText("Parcialmente correcto")).toBeInTheDocument();
    fireEvent.click(boton("Ver 2 registros"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/verifactu/registros?envioId=e1"));
    fireEvent.click(boton(/Envío del/));
    await waitFor(() => expect(get).toHaveBeenLastCalledWith("/verifactu/registros"));
  });
});

describe("Un registro", () => {
  it("se subsana cambiando solo lo que no consta en la factura", async () => {
    post.mockResolvedValue({ id: "r3" });
    const router = montar("/verifactu/r2");
    await pulsar("Subsanar");
    const d = within(await screen.findByRole("dialog"));
    expect(d.getByRole("note")).toHaveTextContent("1237 · El valor del campo CalificacionOperacion no es correcto.");
    expect(d.getByLabelText("Identificación")).toHaveAttribute("readonly");
    await waitFor(() => expect(d.getAllByRole("option", { name: "N1 · No sujeta" })).toHaveLength(2));
    fireEvent.change(d.getByLabelText("Calificación, línea 2"), { target: { value: "N1" } });
    fireEvent.click(d.getByLabelText("NIF no censado en la AEAT"));
    fireEvent.click(d.getByRole("button", { name: "Generar registro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/verifactu/registros/r2/subsanar", { descripcion: null, destinatario: null, noCensado: true, claves: [{ parte: 1, claveRegimen: "01", calificacion: "N1" }] }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/verifactu/r3"));
    expect(await screen.findByText("Alta · subsanación")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Subsanar" })).toBeNull();
  });

  it("propone las claves que tienen ahora los tipos de IVA si el desglose es el mismo", () => {
    const actual = { ...declarado, desglose: [declarado.desglose[0], { ...declarado.desglose[1], claveRegimen: "02", calificacion: "E2" }] };
    expect(clavesPropuestas(declarado, actual)[1]).toEqual({ claveRegimen: "02", calificacion: "E2" });
    expect(clavesPropuestas(declarado, { ...actual, desglose: [actual.desglose[1]] })[1]).toEqual({ claveRegimen: "01", calificacion: "E1" });
    expect(clavesPropuestas(declarado, null)).toHaveLength(2);
    expect(nombreRegistro({ clase: "Anulacion", correccion: true })).toBe("Anulación · repetida");
  });

  it("el aceptado con errores se marca como revisado", async () => {
    respuestas["/verifactu/registros/r2"] = detalle({ ...RECHAZADO, estado: "AceptadoConErrores", codigoError: 2005 });
    montar("/verifactu/r2");
    await pulsar("Marcar como revisado");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Marcar como revisado" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/verifactu/registros/r2/revisado", {}));
  });

  it("una anulación rechazada se repite entera y la cadena avisa si la huella no cuadra", async () => {
    post.mockResolvedValue({ id: "r3" });
    respuestas["/verifactu/registros/r2"] = detalle({ ...RECHAZADO, clase: "Anulacion", tipoFactura: null, cuota: null, importe: null }, { declarado: null, huellaCorrecta: false, numeroAnterior: "FA2026/000001" });
    montar("/verifactu/r2");
    fireEvent.click(await screen.findByRole("tab", { name: "Encadenamiento" }));
    expect(screen.getByRole("alert")).toHaveTextContent("La huella no corresponde a los datos del registro.");
    expect(screen.queryByRole("tab", { name: "Declaración" })).toBeNull();
    fireEvent.click(boton("Repetir anulación"));
    fireEvent.click(await screen.findByRole("button", { name: "Generar registro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/verifactu/registros/r2/subsanar", {}));
  });
});

describe("Configuración", () => {
  const abrir = async (mas: Partial<SituacionVerifactu> = {}) => {
    respuestas["/verifactu"] = { ...SITUACION, ...mas };
    montar("/verifactu?vista=configuracion");
    await screen.findByRole("region", { name: "Presentación" });
  };

  it("sin certificado no se puede activar, y se carga con su contraseña", async () => {
    await abrir({ modalidad: "NoVerifactu", certificado: null, pendientes: 0 });
    expect(boton("Activar VERI*FACTU")).toBeDisabled();
    fireEvent.click(boton("Cargar certificado"));
    const d = within(screen.getByRole("dialog"));
    fireEvent.click(d.getByRole("button", { name: "Cargar" }));
    expect(await d.findByText("Falta el fichero del certificado.")).toBeInTheDocument();
    respuestas["/verifactu"] = { ...SITUACION, modalidad: "NoVerifactu" };
    post.mockResolvedValue(respuestas["/verifactu"]);
    fireEvent.change(d.getByLabelText("Fichero (.pfx, .p12)"), { target: { files: [new File(["hola"], "ana.pfx")] } });
    fireEvent.change(d.getByLabelText("Contraseña"), { target: { value: "secreta" } });
    fireEvent.click(d.getByRole("button", { name: "Cargar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/verifactu/certificado", { fichero: btoa("hola"), clave: "secreta" }));
    await waitFor(() => expect(boton("Activar VERI*FACTU")).toBeEnabled());

    respuestas["/verifactu"] = SITUACION;
    fireEvent.click(boton("Activar VERI*FACTU"));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Activar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/empresas/actual/modalidad-facturacion", { modalidadFacturacion: "Verifactu" }));
  });

  it("el paso a producción se confirma y se puede dejar sin responsable", async () => {
    await abrir();
    await waitFor(() => expect(screen.getByLabelText("Responsable")).toHaveDisplayValue("Ana"));
    expect(within(screen.getByLabelText("Responsable")).getAllByRole("option").map((o) => o.textContent)).toEqual(["Ninguno", "Ana", "Luis"]);
    expect(boton("Guardar")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Entorno"), { target: { value: "Produccion" } });
    fireEvent.change(screen.getByLabelText("Responsable"), { target: { value: "" } });
    fireEvent.change(screen.getByLabelText("NIF del representante"), { target: { value: "12345678z" } });
    fireEvent.change(screen.getByLabelText("Nombre del representante"), { target: { value: " Gestoría Ruiz " } });
    fireEvent.click(boton("Guardar"));
    const d = screen.getByRole("alertdialog");
    expect(d).toHaveTextContent("hasta el 31/12/2026. Los 3 registros de prueba pendientes no se remitirán.");
    expect(put).not.toHaveBeenCalled();
    fireEvent.click(within(d).getByRole("button", { name: "Pasar a producción" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/verifactu/configuracion", { entorno: "Produccion", representanteNif: "12345678Z", representanteNombre: "Gestoría Ruiz", finRemision: false, responsableId: "00000000-0000-0000-0000-000000000000" }));
  });

  it("en producción no se vuelve a pruebas ni se desactiva: se comunica el fin", async () => {
    await abrir({ entorno: "Produccion", enProduccionDesde: "2026-11-02" });
    expect(screen.getByLabelText("Entorno")).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Desactivar" })).toBeNull();
    fireEvent.click(boton("Finalizar remisión"));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Comunicar fin" }));
    await waitFor(() => expect(put.mock.calls[0][1]).toMatchObject({ finRemision: true, responsableId: "u1" }));
  });

  it("quien no puede cambiar los ajustes solo lo ve", async () => {
    permisos.quitados = ["empresa.ajustes"];
    await abrir({ certificado: { ...CERTIFICADO, deOtro: true, porCaducar: true } });
    expect(screen.queryByRole("button", { name: /Guardar|Sustituir|Quitar|Desactivar/ })).toBeNull();
    expect(screen.getByLabelText("Entorno")).toBeDisabled();
    expect(screen.getByRole("alert")).toHaveTextContent("Caduca el 01/01/2028.");
    expect(get).not.toHaveBeenCalledWith("/usuarios");
  });
});

describe("Sistema", () => {
  it("comprueba la cadena y no enseña una declaración sin suscribir", async () => {
    montar("/verifactu?vista=sistema");
    expect(await screen.findByText("Pendiente de suscribir por el fabricante.")).toBeInTheDocument();
    post.mockResolvedValueOnce({ registros: 12, incorrectos: 1, fallos: [{ orden: 7, numero: "FA2026/000007", motivo: "La huella no corresponde a sus datos." }] }).mockResolvedValueOnce({ registros: 12, incorrectos: 0, fallos: [] });
    fireEvent.click(boton("Comprobar cadena"));
    expect(await screen.findByRole("alert")).toHaveTextContent("1 de 12 registros con incidencias.");
    expect(screen.getByRole("table", { name: "Incidencias de la cadena" })).toHaveTextContent("7FA2026/000007La huella no corresponde a sus datos.");
    await pulsar("Comprobar cadena");
    expect(await screen.findByText("12 registros. Cadena correcta.")).toBeInTheDocument();
  });

  it("la declaración responsable sale con los datos completos del fabricante", async () => {
    respuestas["/verifactu"] = { ...SITUACION, sistema: { ...SITUACION.sistema, direccion: "Calle Mayor 1, 30001 Murcia", suscrita: "2026-12-01", lugar: "Murcia", telefono: "968000000" } };
    montar("/verifactu?vista=sistema");
    const seccion = await screen.findByRole("region", { name: "Declaración responsable" });
    expect(seccion).toHaveTextContent("1.j Dirección postal de la entidad productoraCalle Mayor 1, 30001 Murcia");
    expect(seccion).toHaveTextContent("1.l Fecha y lugar01/12/2026, Murcia");
  });
});

describe("Aviso permanente", () => {
  const aviso = (activo = true) => {
    const router = createMemoryRouter([{ path: "*", element: <AvisoVerifactu empresaId="e" activo={activo} /> }], { initialEntries: ["/facturas"] });
    return { router, ...render(<RouterProvider router={router} />) };
  };
  const revisar = async (router: ReturnType<typeof createMemoryRouter>) => {
    await pulsar("Revisar");
    return router.state.location.pathname + router.state.location.search;
  };

  it("dice cuántos quedan sin remitir, desde cuándo y por qué", async () => {
    respuestas["/verifactu/aviso"] = { pendientes: 2, desde: "2026-12-01T10:00:00Z", incidencia: "No se puede conectar con la AEAT.", porCorregir: 1, certificadoHasta: null };
    const { router } = aviso();
    const a = await screen.findByRole("status");
    expect(a).toHaveTextContent(/2 registros sin remitir a la AEAT desde el .*\. No se puede conectar con la AEAT\./);
    expect(a).toHaveTextContent("1 registro por corregir.");
    expect(await revisar(router)).toBe("/verifactu");
  });

  it("lleva a lo que hay que corregir o al certificado", async () => {
    respuestas["/verifactu/aviso"] = { pendientes: 0, desde: null, incidencia: null, porCorregir: 1, certificadoHasta: null };
    const uno = aviso();
    expect(await revisar(uno.router)).toBe("/verifactu?situacion=PorCorregir");
    uno.unmount();
    respuestas["/verifactu/aviso"] = { pendientes: 0, desde: null, incidencia: null, porCorregir: 0, certificadoHasta: "2020-01-01T00:00:00Z" };
    const { router } = aviso();
    expect(await screen.findByText("El certificado electrónico caducó el 01/01/2020.")).toBeInTheDocument();
    expect(await revisar(router)).toBe("/verifactu?vista=configuracion");
  });

  it("sin nada que decir, o si la empresa no remite, no aparece", async () => {
    aviso(false);
    expect(get).not.toHaveBeenCalled();
    respuestas["/verifactu/aviso"] = undefined;
    aviso();
    await waitFor(() => expect(get).toHaveBeenCalledWith("/verifactu/aviso"));
    expect(screen.queryByRole("status")).toBeNull();
  });
});

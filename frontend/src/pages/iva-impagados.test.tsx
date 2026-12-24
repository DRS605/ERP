// V3c: recuperar el IVA de lo que no se cobra, desde su pantalla, desde la factura y con el concurso del cliente en su ficha.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));
vi.mock("../lib/hoy", async (original) => ({ ...(await original<object>()), hoyIso: () => "2026-12-24" }));

import { CamposConcurso, cuerpoConcurso, revisarConcurso, type ConcursoEscrito } from "../components/ConcursoCliente";
import type { CobroFactura, CorreccionFactura, Factura, Rectificacion } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { faltaPorHacer, plazoIva, type IvaImpagado, type RecuperacionIva, type SituacionIva } from "../lib/ivaImpagados";
import { Facturas } from "./Facturas";
import { IvaImpagados } from "./IvaImpagados";

const situacion = (mas: Partial<SituacionIva> = {}): SituacionIva =>
  ({ estado: "SePuede", porConcurso: false, motivo: null, desde: "2026-10-01", hasta: "2027-10-01", importe: 121, base: 100, cuota: 21, tramos: [], ...mas });
const impagado = (id: string, numero: string, mas: Partial<IvaImpagado> = {}): IvaImpagado => ({
  facturaId: id, numero, fecha: "2026-04-01", clienteId: "c1", clienteNombre: "Hotel SA", divisa: "EUR", total: 121, vence: "2026-05-01", pendiente: 121, situacion: situacion(),
  reclamaciones: [{ id: `r-${id}`, fecha: "2026-10-25", medio: "Fehaciente", referencia: "NB1", notas: null }], garantizado: 0, enConcurso: false, esAdministracion: false, ...mas,
});
const recuperacion = (mas: Partial<RecuperacionIva> = {}): RecuperacionIva => ({
  id: "x1", numero: "R2026/000004", tipo: "R3", fecha: "2026-12-18", clienteId: "c1", clienteNombre: "Hotel SA", divisa: "EUR", base: 100, cuota: 21, credito: 121, facturas: [{ id: "f9", numero: "FA2026/000009", fecha: "2026-03-01" }],
  enviadaEn: null, comunicarHasta: "2027-01-18", comunicacion: null, queda: 121, quedaCuota: 21, cobradoDespues: 0, concursoConcluido: false, repercutidas: [], ...mas,
});
const FACTURAS = [
  impagado("f1", "FA2026/000001"),
  impagado("f2", "FA2026/000002", { situacion: situacion({ estado: "FaltaReclamar", motivo: "Falta reclamarle el cobro." }), reclamaciones: [] }),
  impagado("f3", "FA2026/000003", { situacion: situacion({ estado: "NoProcede", motivo: "No lleva IVA que recuperar.", cuota: 0 }) }),
];
const PREVISTA = [{ clienteId: "c1", clienteNombre: "Hotel SA", porConcurso: false, facturaIds: ["f1"], rectificativa: { serie: "R", tipo: "R3", fecha: "2026-12-24", credito: 121, divisa: "EUR", avisos: [],
  lineas: [{ descripcion: "Base no cobrada de la factura FA2026/000001", base: -100, porcentajeIva: 21 }], importes: { base: -100, iva: -21, recargo: 0, retencion: 0, total: -121 } } }];

let respuestas: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  respuestas = { "/iva-impagados": { granEmpresa: false, ventasAnteriores: 0, facturas: FACTURAS }, "/iva-impagados/recuperaciones": [recuperacion()] };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/iva-impagados/prever" ? PREVISTA : r === "/iva-impagados" ? { hechas: [{ id: "x2", numero: "R2026/000005", fecha: "2026-12-24" }], fallos: [] } : undefined));
  put.mockResolvedValue({});
  del.mockResolvedValue(undefined);
});
function montar(ruta = "/iva-impagados") {
  const router = createMemoryRouter([{ path: "/iva-impagados", element: <IvaImpagados /> }, { path: "/facturas/:id?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));

describe("El IVA de las facturas que no se cobran", () => {
  it("enseña las que tienen remedio y deja ver las demás", async () => {
    montar();
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Falta reclamar")).toBeInTheDocument();
    expect(screen.queryByText("FA2026/000003")).toBeNull();
    fireEvent.click(screen.getByLabelText("Ver también otra de la que no se recupera el IVA"));
    expect(screen.getByText("FA2026/000003")).toBeInTheDocument();
    expect(screen.getByText("Se puede a los 6 meses")).toBeInTheDocument();
  });

  it("recupera el de las elegidas, viendo antes lo que sale, y lleva a lo recuperado", async () => {
    const router = montar();
    fireEvent.click(await screen.findByLabelText("Elegir FA2026/000001"));
    pulsar(/Recuperar 21,00/);
    const dialogo = await screen.findByRole("dialog", { name: "Recuperar el IVA" });
    expect(await within(dialogo).findByText("FA2026/000001")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Explicación que sale en la rectificativa"), { target: { value: "Burofax sin contestar" } });
    fireEvent.click(await within(dialogo).findByRole("button", { name: "Emitir la rectificativa" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/iva-impagados", expect.objectContaining({ facturaIds: ["f1"], fecha: "2026-12-24", motivo: "Burofax sin contestar" })));
    await waitFor(() => expect(router.state.location.search).toBe("?ver=recuperado"));
  });

  it("no deja recuperar si a alguna de las elegidas le falta algo, pero sí anotar que se han reclamado todas", async () => {
    montar();
    fireEvent.click(await screen.findByLabelText("Elegir FA2026/000001"));
    fireEvent.click(screen.getByLabelText("Elegir FA2026/000002"));
    expect(screen.getByRole("button", { name: "Recuperar el IVA" })).toBeDisabled();
    pulsar("Anotar una reclamación");
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Referencia"), { target: { value: "NB777" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anotar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/iva-impagados/reclamaciones", { facturaIds: ["f1", "f2"], fecha: "2026-12-24", medio: "Fehaciente", referencia: "NB777", notas: null }));
  });

  it("de una factura se ve su situación, se quita una reclamación y se dice lo que está avalado", async () => {
    montar();
    fireEvent.click(await screen.findByText("FA2026/000001"));
    let dialogo = await screen.findByRole("dialog", { name: /FA2026\/000001/ });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Quitar" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/iva-impagados/f1/reclamaciones/r-f1"));
    dialogo = await screen.findByRole("dialog", { name: /FA2026\/000001/ });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Parte avalada o asegurada…" }));
    poner("Importe", "60,50");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/iva-impagados/f1/garantizado", { importe: 60.5 }));
  });

  it("de lo recuperado dice qué falta, y se anota cuándo se le comunicó a Hacienda", async () => {
    montar("/iva-impagados?ver=recuperado");
    expect(await screen.findByText("Falta comunicarla a Hacienda, hasta el 18/01/2027.")).toBeInTheDocument();
    pulsar("Anotar comunicación");
    poner("Presentada el", "2026-12-22");
    poner("Número del justificante", " 9521234 ");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/iva-impagados/recuperaciones/x1/comunicacion", { fecha: "2026-12-22", justificante: "9521234" }));
  });

  it("vuelve a repercutirlo diciendo por qué", async () => {
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/prever") ? { ...PREVISTA[0].rectificativa, importes: { base: 100, iva: 21, recargo: 0, retencion: 0, total: 121 } } : { id: "x3", numeroCompleto: "R2026/000006" }));
    montar("/iva-impagados?ver=recuperado");
    fireEvent.click(await screen.findByRole("button", { name: "Volver a repercutir" }));
    const dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).queryByRole("option", { name: "Se ha concluido su concurso" })).toBeNull();
    await within(dialogo).findByText(/Se le repercuten/);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Emitir la rectificativa" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/iva-impagados/recuperaciones/x1/volver-a-repercutir", expect.objectContaining({ motivo: "Acuerdo", fecha: "2026-12-24" })));
  });

  it("sin permiso para facturar solo se mira", async () => {
    permisos.sin = "factura.emitir";
    montar();
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Recuperar/ })).toBeNull();
    expect(screen.queryByLabelText("Elegir FA2026/000001")).toBeNull();
  });

  it("lo que queda por hacer va de lo más urgente a lo menos", () => {
    const texto = (mas: Partial<RecuperacionIva>, hoy = "2026-12-24") => faltaPorHacer(recuperacion(mas), hoy);
    expect(texto({ concursoConcluido: true, cobradoDespues: 5 })?.texto).toMatch(/concurso se ha concluido/);
    expect(texto({ cobradoDespues: 5 })).toMatchObject({ urge: true });
    expect(texto({}, "2027-01-19")).toMatchObject({ urge: true, texto: "Tenía que comunicarse a Hacienda hasta el 18/01/2027." });
    expect(texto({ comunicacion: { fecha: "2026-12-20", justificante: null } })?.texto).toBe("Falta enviársela al cliente.");
    expect(texto({ comunicacion: { fecha: "2026-12-20", justificante: null }, enviadaEn: "2026-12-20T10:00:00Z" })).toBeNull();
    expect(plazoIva(situacion({ estado: "AunNo" }))).toBe("Desde el 01/10/2026");
    expect(plazoIva(situacion({ estado: "NoProcede" }))).toBe("");
  });
});

describe("La factura con su IVA recuperado", () => {
  const COBRO: CobroFactura = { total: 121, cobrado: 21, pendiente: 100, situacion: "Vencida", vencimientos: [], cobros: [
    { id: "m1", fecha: "2026-12-18", importe: 21, metodo: "IVA recuperado", remesaId: null, remesaNumero: null, importeDivisa: null, diferenciaCambio: null, compensadaCon: { id: "x1", numeroCompleto: "R2026/000004" } } as unknown as CobroFactura["cobros"][number]] };
  const correccion: CorreccionFactura = { id: "x1", numero: "R2026/000004", fecha: "2026-12-18", metodo: "Diferencias", deImpago: true, cambia: { base: -100, iva: -21, recargo: 0, retencion: 0, total: -121 } };
  const abrir = async (factura: Factura, cobro = COBRO) => { Object.assign(respuestas, { "/facturas/f1": factura, "/facturas/f1/cobro": cobro, "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] } }); montar("/facturas/f1"); await screen.findByRole("tab", { name: "Factura" }); };

  it("lo dice, y no deja ni corregirla ni deshacer lo que apuntó", async () => {
    await abrir(facturaDePrueba({ correcciones: [correccion] }));
    expect(await screen.findByText(/Su IVA se recuperó con/)).toHaveTextContent("R2026/000004 del 18/12/2026: 21,00 €");
    expect(screen.queryByText(/Corregida/)).toBeNull();
    expect(screen.queryByRole("button", { name: "Rectificar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular…" })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Vencimientos y cobros" }));
    expect(await screen.findByText("IVA recuperado")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Deshacer" })).toBeNull();
  });

  it("si se ha vuelto a repercutir, se puede corregir", async () => {
    await abrir(facturaDePrueba({ correcciones: [correccion, { ...correccion, id: "x3", numero: "R2026/000006", cambia: { base: 100, iva: 21, recargo: 0, retencion: 0, total: 121 } }] }));
    expect(await screen.findByText(/Se volvió a repercutir con/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Rectificar" })).toBeInTheDocument();
  });

  it("la rectificativa explica lo que es y si se ha comunicado", async () => {
    const rectificacion: Rectificacion = { causa: "Impago", tipo: "R3", metodo: "Diferencias", motivo: "Burofax sin contestar", deImpago: true, vuelveARepercutirId: null, comunicacionAeat: { fecha: "2026-12-20", justificante: "952" },
      facturas: [{ id: "f9", numeroCompleto: "FA2026/000009", numero: "FA2026/000009", fecha: "2026-04-01" }], importe: { base: -100, iva: -21, recargo: 0, retencion: 0, total: -121 } } as unknown as Rectificacion;
    await abrir(facturaDePrueba({ tipo: "Rectificativa", numeroCompleto: "R2026/000004", total: -121, baseImponible: -100, cuotaIva: -21, rectificacion }), { ...COBRO, total: -121, cobrado: -121, pendiente: 0, situacion: "Cobrada", cobros: [] });
    const nota = await screen.findByText(/Recupera el IVA que el cliente no ha pagado/);
    expect(nota).toHaveTextContent("Comunicada a Hacienda el 20/12/2026, justificante 952.");
    expect(await screen.findByText("Recupera el IVA")).toBeInTheDocument();
    expect(screen.queryByText("Cobrada")).toBeNull();
  });

  it("en una vencida sale qué se puede hacer con su IVA", async () => {
    respuestas["/iva-impagados/f1"] = impagado("f1", "FA2026/000001");
    await abrir(facturaDePrueba(), { ...COBRO, cobrado: 0, pendiente: 121, cobros: [] });
    fireEvent.click(screen.getByRole("tab", { name: "Vencimientos y cobros" }));
    const seccion = await screen.findByRole("region", { name: "El IVA de lo que no se ha cobrado" });
    expect(within(seccion).getByText("Se puede recuperar")).toBeInTheDocument();
    fireEvent.click(within(seccion).getByRole("button", { name: "Recuperar el IVA…" }));
    expect(await screen.findByRole("dialog", { name: "Recuperar el IVA" })).toBeInTheDocument();
  });

  it("en la lista se ve con cuál se recuperó, y esas no se eligen para corregirlas juntas", async () => {
    respuestas["/facturas/lista"] = { hayMas: false, facturas: [
      facturaEnLista({ ivaRecuperadoCon: ["R2026/000004"], situacion: "Vencida" }),
      facturaEnLista({ id: "x1", numeroCompleto: "R2026/000004", tipo: "Rectificativa", corrige: ["FA2026/000001"], recuperaIva: true, situacion: "Cobrada", total: -121, cobrado: -121, pendiente: 0 })] };
    montar("/facturas");
    expect(await screen.findByText(/IVA recuperado con/)).toHaveTextContent("R2026/000004");
    expect(screen.getByText("Recupera el IVA")).toBeInTheDocument();
  });
});

describe("El concurso de un cliente", () => {
  const CONCURSO: ConcursoEscrito = { fechaAuto: "2026-11-19", fechaPublicacion: "2026-11-26", juzgado: " Mercantil 2 ", procedimiento: "", administrador: "", administradorEmail: "", fechaConclusion: "", conclusion: "Pagado" };

  it("se marca, se escribe y sin concluir no lleva motivo", () => {
    const onCambio = vi.fn();
    const { rerender } = render(<CamposConcurso valor={null} onCambio={onCambio} />);
    expect(screen.queryByLabelText(/Fecha del auto/)).toBeNull();
    fireEvent.click(screen.getByLabelText("Está o ha estado en concurso"));
    expect(onCambio).toHaveBeenLastCalledWith(expect.objectContaining({ fechaAuto: "", conclusion: "Otra" }));
    rerender(<CamposConcurso valor={CONCURSO} onCambio={onCambio} />);
    expect(screen.queryByLabelText("Por qué se ha concluido")).toBeNull();
    fireEvent.change(screen.getByLabelText("Concluido el"), { target: { value: "2026-12-20" } });
    expect(onCambio).toHaveBeenLastCalledWith({ ...CONCURSO, fechaConclusion: "2026-12-20" });
    fireEvent.click(screen.getByLabelText("Está o ha estado en concurso"));
    expect(onCambio).toHaveBeenLastCalledWith(null);
  });

  it("se revisa antes de guardarlo", () => {
    expect(revisarConcurso(null)).toBeNull();
    expect(revisarConcurso({ ...CONCURSO, fechaPublicacion: "" })).toMatch(/hacen falta la fecha del auto/);
    expect(revisarConcurso({ ...CONCURSO, fechaPublicacion: "2026-11-01" })).toMatch(/publicado antes/);
    expect(cuerpoConcurso(CONCURSO)).toMatchObject({ juzgado: "Mercantil 2", procedimiento: null, conclusion: null });
    expect(cuerpoConcurso({ ...CONCURSO, fechaConclusion: "2026-12-20" })).toMatchObject({ conclusion: "Pagado" });
  });
});

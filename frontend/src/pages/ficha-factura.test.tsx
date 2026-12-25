// V2c1: la factura a página completa (cuándo y dónde se cobra, su registro, sus notas) y la lista filtrada en el servidor.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { cuerpoFactura, faltaPorRepartir, filtrosApi, filtrosDeConsulta, formularioDeFactura, unosCuantos, type CobroFactura, type Factura } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { Facturas } from "./Facturas";
import { Remesas } from "./Remesas";

const plazo = (numero: number, fecha: string, importe: number, mas: Partial<CobroFactura["vencimientos"][number]> = {}) =>
  ({ numero, fecha, importe, pendiente: importe, vencido: false, remesaId: null, remesaNumero: null, remesaCobrada: false, ...mas });
const FACTURA = facturaDePrueba({
  formaPagoId: "fp1", formaPagoNombre: "Transferencia 30-60", cuentaCobro: { cuentaId: "b1", iban: "ES9121000418450200051332", banco: "CaixaBank" },
  vencimientos: [{ numero: 1, fecha: "2026-12-31", importe: 60 }, { numero: 2, fecha: "2027-01-30", importe: 61 }],
  huella: "ABC123", huellaAnterior: "ABC122", fechaHoraGenRegistro: "2026-12-01T10:00:00+01:00", observaciones: "Entregar por la mañana",
});
const COBRO: CobroFactura = { total: 121, cobrado: 0, pendiente: 121, situacion: "PorCobrar", vencimientos: [plazo(1, "2026-12-31", 60), plazo(2, "2027-01-30", 61)], cobros: [] };

let respuestas: Record<string, unknown>;
const servir = (factura: Factura, cobro: CobroFactura = COBRO) => Object.assign(respuestas, { "/facturas/f1": factura, "/facturas/f1/cobro": cobro });
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  respuestas = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] }, "/comerciales": [{ id: "co1", nombre: "Ana" }],
    "/formas-pago": [{ id: "fp1", nombre: "Transferencia 30-60", medio: "Transferencia" }, { id: "fp2", nombre: "Giro a 90", medio: "Domiciliacion" }],
    "/tesoreria/cuentas-bancarias/opciones": [{ id: "b1", alias: "Principal", iban: "ES9121000418450200051332", activa: true }, { id: "b2", alias: "Campaña", iban: "ES7921000813610123456789", activa: true }],
  };
  servir(FACTURA);
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]] ?? []));
  put.mockResolvedValue({});
  post.mockResolvedValue({});
});

function montar(ruta = "/facturas/f1") {
  const router = createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }, { path: "/remesas", element: <Remesas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
async function enPestana(nombre: string) {
  montar();
  fireEvent.click(await screen.findByRole("tab", { name: nombre }));
}
const poner = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const guardar = () => fireEvent.click(screen.getByRole("button", { name: "Guardar" }));

describe("Los conceptos adicionales de una línea", () => {
  it("van debajo de ella y no repiten de qué documento sale", async () => {
    const [l] = FACTURA.lineas;
    const deAlbaran = { albaranId: "a1", albaranNumero: "ALB-1" };
    servir({ ...FACTURA, lineas: [{ ...l, ...deAlbaran, id: "l1", descripcion: "Naranja" }, { ...l, id: "l2", descripcion: "Envases", calculoCargo: "PorBulto", cargoDeLineaId: "l1" }, { ...l, ...deAlbaran, id: "l3", descripcion: "Limón" }] });
    montar();
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    const filas = within(tabla).getAllByRole("row").slice(1).map((f) => [f.className, f.textContent!.replace(/\u00a0/g, " ")]);
    expect(filas.map(([clase]) => clase.includes("concepto-linea"))).toEqual([false, false, true, false]);
    expect(filas[0][1]).toContain("ALB-1");
    expect(filas.slice(1).some(([, texto]) => texto.includes("ALB-1"))).toBe(false);
  });
});

describe("Lo pagado por cuenta del cliente", () => {
  it("va detrás de los impuestos, y a quién se le pagó solo se ve aquí", async () => {
    servir(facturaDePrueba({
      divisa: "USD", total: 126, enDivisa: { base: 125, iva: 26.25, recargo: 0, retencion: 0, suplidos: 6.25, total: 157.5 },
      suplidos: [{ id: "s1", concepto: "Tasas", justificante: "DUA 1", importe: 5, importeDivisa: 6.25, acreedorId: "v7", acreedorNombre: "Gestoría Mar", cuentaContable: "5550001" }],
    }));
    montar();
    const totales = (await screen.findByText("Suplido: Tasas (DUA 1)")).closest(".totales-documento")!;
    expect(totales.textContent!.replace(/\u00a0/g, " ")).toMatch(/Base imponible125,00 .*Suplido: Tasas \(DUA 1\)6,25 .*Total157,50 /);
    expect(screen.getByText(/Datos internos/)).toHaveTextContent("Datos internos: Tasas, para Gestoría Mar, cuenta 5550001.");
  });
});

describe("Cuándo y dónde se cobra una factura", () => {
  it("se cambian sus vencimientos y la cuenta, y solo se guarda si suman lo que la factura", async () => {
    await enPestana("Vencimientos y cobros");
    poner("Importe del vencimiento 1", "50");
    expect(screen.getByRole("alert")).toHaveTextContent("Faltan 10,00 € por repartir.");
    guardar();
    expect(await screen.findByText(/Los vencimientos deben sumar 121,00/)).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();

    // Uno nuevo se lleva lo que falta.
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir un vencimiento" }));
    expect(screen.queryByText(/por repartir/)).toBeNull();
    poner("Fecha del vencimiento 3", "2027-03-01");
    await screen.findByRole("option", { name: /Campaña/ });
    poner("Cuenta de ingreso", "b2");
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/facturas/f1/gestion", {
      referencia: null, notasInternas: null, formaPagoId: "fp1", cuentaCobro: { cuentaId: "b2" },
      vencimientos: [{ fecha: "2026-12-31", importe: 50 }, { fecha: "2027-01-30", importe: 61 }, { fecha: "2027-03-01", importe: 10 }],
    }));
  });

  it("otra forma de pago trae sus vencimientos y su cuenta", async () => {
    respuestas["/facturas/f1/vencimientos/propuesta?formaPagoId=fp2"] = { vencimientos: [{ fecha: "2027-03-01", importe: 121 }], cuentaCobro: null };
    await enPestana("Vencimientos y cobros");
    await screen.findByRole("option", { name: "Giro a 90" });
    poner("Forma de pago", "fp2");
    await waitFor(() => expect(screen.getByLabelText("Fecha del vencimiento 1")).toHaveValue("2027-03-01"));
    expect(screen.queryByLabelText("Fecha del vencimiento 2")).toBeNull();
    expect(screen.getByLabelText("Cuenta de ingreso")).toHaveValue("");
  });

  it("lo que va en una remesa no se toca, y lleva a ella", async () => {
    servir(FACTURA, { ...COBRO, vencimientos: [plazo(1, "2026-12-31", 60, { remesaId: "r1", remesaNumero: 7 }), plazo(2, "2027-01-30", 61)] });
    respuestas["/tesoreria/remesas/r1"] = { id: "r1", numero: 7, estado: "Generada", formato: "SepaXml", fecha: "2026-12-20", total: 60, lineas: [] };
    await enPestana("Vencimientos y cobros");
    const tabla = await screen.findByRole("table", { name: "Vencimientos de la factura" });
    expect(within(tabla).getAllByRole("row")[1]).toHaveTextContent("31/12/2026");
    expect(screen.queryByLabelText("Fecha del vencimiento 1")).toBeNull();
    expect(screen.queryByRole("button", { name: "Quitar el vencimiento 1" })).toBeNull();
    expect(screen.getByLabelText("Fecha del vencimiento 2")).toBeInTheDocument();
    fireEvent.click(within(tabla).getByText("En la remesa 7"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tesoreria/remesas/r1"));
  });

  it("se cobra lo que vence antes, por la forma de pago de la factura", async () => {
    servir({ ...FACTURA, formaPagoId: "fp2" }, { ...COBRO, cobrado: 60, pendiente: 61, vencimientos: [plazo(1, "2026-12-31", 60, { pendiente: 0 }), plazo(2, "2027-01-30", 61)] });
    montar();
    await waitFor(() => expect(get).toHaveBeenCalledWith("/formas-pago?uso=cobros"));
    fireEvent.click(await screen.findByRole("button", { name: "Registrar cobro" }));
    const dialogo = await screen.findByRole("dialog", { name: "Cobrar FA2026/000001" });
    expect(within(dialogo).getByLabelText("Importe (€)")).toHaveValue(61);
    expect(within(dialogo).getByLabelText("Método")).toHaveValue("Domiciliacion");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar cobro" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cobros", expect.objectContaining({ facturaId: "f1", importe: 61, metodo: "Domiciliacion" })));
  });
});

describe("Lo que se puede hacer con una factura", () => {
  it("la referencia y las notas se guardan; lo declarado no se toca", async () => {
    montar();
    await screen.findByRole("heading", { name: "Factura FA2026/000001" });
    expect(screen.queryByRole("textbox", { name: /Descripción/ })).toBeNull();
    poner("Pedido o referencia del cliente", " PO-9 ");
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    expect(screen.getByText("Entregar por la mañana")).toBeInTheDocument();
    poner("Notas internas", "Paga siempre tarde");
    guardar();
    await waitFor(() => expect(put).toHaveBeenCalledWith("/facturas/f1/gestion", expect.objectContaining({ referencia: "PO-9", notasInternas: "Paga siempre tarde" })));
  });

  it("una anulada solo admite notas: ni se cobra, ni se envía, ni se cambia cómo se cobra", async () => {
    servir({ ...FACTURA, estado: "Anulada", motivoAnulacion: "Duplicada", huellaAnulacion: "FFF999", fechaHoraAnulacion: "2026-12-03T09:00:00+01:00" }, { ...COBRO, situacion: "Anulada", pendiente: 0 });
    montar();
    expect(await screen.findByText("Esta factura está anulada. Motivo de la anulación: Duplicada")).toBeInTheDocument();
    for (const no of ["Anular…", "Rectificar", "Enviar", "Registrar cobro"]) expect(screen.queryByRole("button", { name: no })).toBeNull();
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Vencimientos y cobros" }));
    expect(screen.queryByLabelText("Forma de pago")).toBeNull();
    expect(screen.getByText("ES91 2100 0418 4502 0005 1332 · CaixaBank")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Registro fiscal" }));
    expect(screen.getByText("FFF999")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    expect(screen.getByLabelText("Notas internas")).toBeInTheDocument();
  });

  it("quien solo puede leer la ve y la imprime, sin nada que guardar", async () => {
    permisos.sin = "factura.emitir";
    montar();
    await screen.findByRole("heading", { name: "Factura FA2026/000001" });
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Rectificar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Enviar" })).toBeNull();
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeInTheDocument();
  });

  it("dice de qué presupuesto sale lo que se facturó de él, y se puede copiar", async () => {
    servir({ ...FACTURA, lineas: [{ ...FACTURA.lineas[0], presupuestoId: "q1", presupuestoNumero: "P2026/000009", suReferencia: "Aula" }] });
    Object.assign(respuestas, { "/clientes/c1": { id: "c1", nombre: "ACME SL" }, "/facturas/nueva": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null }, documentos: [], facturas: "TodoJunto" } });
    const router = montar();
    expect((await screen.findByText("P2026/000009")).closest("td")).toHaveTextContent("Presupuesto P2026/000009 · Su ref. Aula");
    fireEvent.click(screen.getByRole("button", { name: "Copiar" }));
    await waitFor(() => expect(`${router.state.location.pathname}${router.state.location.search}`).toBe("/facturas/nuevo?copia=f1"));
  });

  it("su registro fiscal enseña la huella, la anterior y el QR", async () => {
    respuestas["/facturas/f1/qr"] = { imagen: "iVBORw0=", encima: "QR tributario:", destacado: null, debajo: "VERI*FACTU" };
    await enPestana("Registro fiscal");
    expect(screen.getByText("ABC123")).toBeInTheDocument();
    expect(screen.getByText("ABC122")).toBeInTheDocument();
    expect(await screen.findByRole("img", { name: "Código QR de la factura" })).toHaveAttribute("src", "data:image/png;base64,iVBORw0=");
  });
});

describe("La lista de facturas", () => {
  it("filtra en el servidor y empieza por lo que diga la dirección", async () => {
    montar("/facturas?situacion=Vencida");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/facturas/lista?situacion=Vencida"));
    await screen.findByRole("option", { name: "Ana" });
    poner("Situación", "sinEnviar");
    poner("Comercial", "co1");
    await waitFor(() => expect(get).toHaveBeenCalledWith(expect.stringMatching(/^\/facturas\/lista\?(?=.*sinEnviar=true)(?=.*comercialId=co1)(?!.*situacion)/)));
    poner("Buscar facturas", "acme");
    await waitFor(() => expect(get).toHaveBeenCalledWith(expect.stringContaining("texto=acme")));
  });

  it("dice lo que falta por cobrar y avisa si no caben todas", async () => {
    respuestas["/facturas/lista"] = {
      hayMas: true, facturas: [
        facturaEnLista({ situacion: "Vencida", cobrado: 21, pendiente: 100, proximoVencimiento: "2026-11-30" }),
        facturaEnLista({ id: "f2", numeroCompleto: "R2026/000001", tipo: "Rectificativa", total: -21, pendiente: 0, situacion: "Cobrada", proximoVencimiento: null, pedidos: ["P1", "P2", "P3", "P4"] }),
      ],
    };
    montar("/facturas");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(fila).toHaveTextContent(/Vencida.*30\/11\/2026.*121,00.*100,00/);
    expect(screen.getByText("R2026/000001").closest("tr")).toHaveTextContent(/Rectificativa.*P1, P2 y 2 más/);
    expect(screen.getByRole("note")).toHaveTextContent("Demasiados resultados.");
  });

  it("dice cómo está en la AEAT si la empresa remite sus registros", async () => {
    respuestas["/facturas/lista"] = {
      hayMas: false, facturas: [
        facturaEnLista({ registro: { estado: "Rechazado", clase: "Alta", requiereAtencion: true } }),
        facturaEnLista({ id: "f2", numeroCompleto: "FA2026/000002", registro: null }),
      ],
    };
    montar("/facturas");
    expect((await screen.findByText("FA2026/000001")).closest("tr")).toHaveTextContent("AEAT: rechazado");
    expect(screen.getByText("FA2026/000002").closest("tr")).not.toHaveTextContent("AEAT");
  });

  it("lo que no cabe en palabras: filtros, vencimientos y formularios", () => {
    expect(filtrosDeConsulta(new URLSearchParams("situacion=Inventada&clienteId=c1"))).toMatchObject({ situacion: "", clienteId: "c1" });
    expect(filtrosApi({ ...filtrosDeConsulta(new URLSearchParams()), situacion: "sinEnviar" })).toEqual({ texto: "", tipo: "", comercialId: "", clienteId: "", desde: "", hasta: "", sinEnviar: "true" });
    expect(unosCuantos(["A", "B", "C"])).toBe("A, B, C");
    const sinCuenta = facturaDePrueba({ cuentaCobro: { cuentaId: null, iban: "ES1", banco: null }, vencimientos: null });
    const form = formularioDeFactura(sinCuenta);
    // La cuenta de la empresa no tiene identificador, y sin vencimientos va todo a su fecha.
    expect(cuerpoFactura(form)).toEqual({ referencia: null, notasInternas: null, formaPagoId: null, cuentaCobro: { cuentaId: null }, vencimientos: [{ fecha: "2026-12-31", importe: 121 }] });
    expect(faltaPorRepartir([...form.plazos, { clave: "x", fecha: "2027-01-01", importe: "0.1" }], 121)).toBe(-0.1);
  });
});

describe("Lo que se devuelve de una factura", () => {
  const conArticulo = (mas: Partial<Factura> = {}) => facturaDePrueba({ lineas: [{ ...FACTURA.lineas[0], productoId: "p1" }], ...mas });

  it("se apunta desde ella, si lleva artículos y sigue valiendo", async () => {
    servir(conArticulo());
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "Devolver" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/devoluciones/nuevo?factura=f1"));
  });

  it.each([["la anulada", { estado: "Anulada" }], ["la rectificativa", { tipo: "Rectificativa" }], ["la que solo lleva conceptos", { lineas: [{ ...FACTURA.lineas[0], productoId: null }] }]] as [string, Partial<Factura>][])("%s no", async (_, mas) => {
    servir(conArticulo(mas));
    montar();
    await screen.findByRole("table", { name: "Líneas" });
    expect(screen.queryByRole("button", { name: "Devolver" })).toBeNull();
  });

  it("la que abona una devolución lleva a ella", async () => {
    servir(conArticulo({ tipo: "Rectificativa", devolucionVentaId: "d1", devolucionVentaNumero: "DV2026/00001" }));
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "DV2026/00001" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/devoluciones/d1"));
  });
});

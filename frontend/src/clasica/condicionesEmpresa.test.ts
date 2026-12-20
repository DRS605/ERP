// T6c1 en la interfaz clásica: «Condiciones» de clientes y proveedores abre su ficha React en la pestaña
// «Empresa» (el modal antiguo con IBAN y cuenta contable sueltos se ha retirado) y la remesa de adeudos
// se abona en el banco propio elegido: quien tiene fijado otro en sus condiciones queda fuera.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [{ id: "c1", codigo: "C001", nombre: "Frutas Levante SL", nifFiscal: "B12345674", email: null, porcentajeIrpfDefecto: 0 }];
const PROVEEDORES = [{ id: "p1", codigo: "P001", nombre: "Envases Sur SL", nifFiscal: "B76543210", esAcreedor: false, formaPago: "Transferencia", porcentajeIrpfDefecto: 0 }];
const pagina = (elementos: unknown[]) => ({ elementos, total: elementos.length, pagina: 1, totalPaginas: 1 });

const BANCOS = [
  { id: "bp1", alias: "Santander", iban: "ES91 0049 1500 0512 3456 7892", banco: "Santander", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES80 0081 0216 7300 0123 4567", banco: "Sabadell", predeterminada: false, activa: true },
  { id: "bp3", alias: "Cerrada", iban: "ES12 0000 0000 0000 0000 0000", banco: null, predeterminada: false, activa: false },
];
const venc = (doc: string, extra: Record<string, unknown> = {}) => ({
  tipo: "Factura", documentoId: doc, numero: 1, totalPlazos: 1, referencia: `FA2026/${doc}`, clienteNombre: `Cliente ${doc}`,
  fechaVencimiento: "2027-01-10", importe: 100, pendiente: 100, domiciliable: true, motivo: null, remesaId: null, remesaNumero: null,
  mandatoReferencia: `MND-${doc}`, esquema: "CORE", secuencia: "FRST", ...extra,
});

describe("Interfaz clásica: condiciones por empresa y banco de abono de la remesa", () => {
  let ui: InterfazClasica;
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;
  const ruta = (fr: HTMLIFrameElement) => new URL(fr.src).pathname + new URL(fr.src).search;
  const listados = () => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.startsWith("/tesoreria/remesas/vencimientos")).map((p) => p.url);

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes/buscar", { cuerpo: pagina(CLIENTES) });
    ui.responder("/clientes", { cuerpo: CLIENTES });
    ui.responder("/proveedores/buscar", { cuerpo: pagina(PROVEEDORES) });
    ui.responder("/proveedores", { cuerpo: PROVEEDORES });
    ui.responder("/empresas/actual", { cuerpo: { iban: "ES9121000418450200051332", identificadorAcreedor: "ES12000B12345674" } });
    ui.responder("/tesoreria/cuentas-bancarias/opciones", { cuerpo: BANCOS });
    ui.responder("/tesoreria/remesas/vencimientos", (p) => ({
      cuerpo: [
        venc("f1"),
        venc("f2", p.url.includes("cuenta=bp2")
          ? { bancoPropio: "Santander", bancoPropioId: "bp1", domiciliable: false, motivo: "se le cobra por Santander: va en una remesa de esa cuenta." }
          : { bancoPropio: "Santander", bancoPropioId: "bp1" }),
      ],
    }));
    ui.win.localStorage.removeItem("alxor.sesion");
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("«Condiciones» del cliente abre su ficha React en la pestaña Empresa, sin modal", async () => {
    ui.win.ir("clientes");
    await ui.esperar();
    (ui.doc.querySelector("button[title='Condiciones de cobro en esta empresa']") as HTMLButtonElement).click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/cliente/c1?pestana=empresa");
    expect(ui.modalAbierto()).toBe(false);
    expect(ui.peticiones.some((p) => p.url.endsWith("/condiciones"))).toBe(false);
    expect(ui.ejecutar("typeof modalCondiciones")).toBe("undefined");
  });

  it("«Condiciones» del proveedor abre su ficha React en la pestaña Empresa", async () => {
    ui.win.ir("proveedores");
    await ui.esperar();
    ui.boton("Condiciones").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/proveedor/p1?pestana=empresa");
    expect(ui.modalAbierto()).toBe(false);
  });

  it("la remesa propone el banco predeterminado, filtra por el elegido y lo envía al generar", async () => {
    ui.responder("/tesoreria/remesa", { cuerpo: { ficheroXml: "<Document/>", nombreArchivo: "remesa-0007.xml", numeroAdeudos: 1, total: 100, omitidas: [], numero: 7, remesaId: "r7" } });
    ui.win.ir("remesas");
    await ui.esperar();

    const banco = ui.doc.getElementById("rem_banco") as HTMLSelectElement;
    expect(banco.value).toBe("bp1");
    expect(Array.from(banco.options).map((o) => o.textContent)).toEqual([
      "El IBAN de los datos de cobro", "Santander · ES91 0049 1500 0512 3456 7892", "Sabadell · ES80 0081 0216 7300 0123 4567",
    ]);
    expect(listados()).toEqual(["/tesoreria/remesas/vencimientos?formato=SepaXml&cuenta=bp1"]);
    const filaF2 = ui.doc.querySelector("input.rem_chk[value='Factura|f2|1']")!.closest("tr")!;
    expect(filaF2.querySelector("span.pill[title^='Banco propio']")?.textContent).toBe("Santander");

    banco.value = "bp2";
    banco.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(listados().pop()).toBe("/tesoreria/remesas/vencimientos?formato=SepaXml&cuenta=bp2");
    const f2 = ui.doc.querySelector("input.rem_chk[value='Factura|f2|1']") as HTMLInputElement;
    expect(f2.disabled).toBe(true);
    expect(f2.closest("tr")!.querySelector("span[title^='se le cobra por Santander']")?.textContent).toBe("Sin domiciliación");

    (ui.doc.querySelector("input.rem_chk[value='Factura|f1|1']") as HTMLInputElement).checked = true;
    ui.boton("Generar remesa SEPA").click();
    await ui.esperar();
    const post = ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/tesoreria/remesa");
    expect(post?.cuerpo).toEqual({
      vencimientos: [{ tipo: "Factura", documentoId: "f1", numero: 1 }], fechaCobro: null, cuentaBancariaId: "bp2", esquema: null,
    });
    // Tras generar se vuelve a pintar con el banco que se eligió.
    expect((ui.doc.getElementById("rem_banco") as HTMLSelectElement).value).toBe("bp2");
  });

  it("con «el IBAN de los datos de cobro» lista sin cuenta y avisa si la empresa no tiene IBAN", async () => {
    ui.responder("/empresas/actual", { cuerpo: { iban: null, identificadorAcreedor: "ES12000B12345674" } });
    ui.win.ir("remesas");
    await ui.esperar();
    expect(ui.doc.getElementById("view")?.textContent).not.toContain("Configura primero");

    const banco = ui.doc.getElementById("rem_banco") as HTMLSelectElement;
    banco.value = "";
    banco.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(listados().pop()).toBe("/tesoreria/remesas/vencimientos?formato=SepaXml");
    expect(ui.doc.getElementById("view")?.textContent).toContain("Configura primero el IBAN e identificador de acreedor");
  });

  it("el detalle de una remesa dice en qué cuenta se abonó", async () => {
    ui.responder("/tesoreria/remesas", { cuerpo: [{ id: "r1", numero: 4, formato: "SepaXml", creadoEn: "2026-12-01", fechaCargo: "2026-12-05", numeroAdeudos: 1, devueltos: 0, total: 100, estado: "Generada" }] });
    ui.responder("/tesoreria/remesas/r1", {
      cuerpo: { id: "r1", numero: 4, formato: "SepaXml", esquema: "CORE", secuencia: "FRST", estado: "Generada", numeroAdeudos: 1, total: 100, ibanAbono: "ES80 0081 0216 7300 0123 4567", lineas: [] },
    });
    ui.win.ir("remesas");
    await ui.esperar();
    ui.win.remVer("r1");
    await ui.esperar();
    expect(ui.doc.getElementById("rem_det")?.textContent).toContain("abono en ES80 0081 0216 7300 0123 4567");
  });
});

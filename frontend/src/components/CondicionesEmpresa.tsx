// Condiciones de un cliente o proveedor en la empresa activa (pestaña «Empresa» de su ficha).
//
// El tercero es del grupo, pero cada empresa le cobra o le paga a su manera: forma de cobro/pago, días hasta
// el vencimiento, días de pago del mes (hasta tres), la cuenta del tercero por la que se le cobra o se le
// paga, el banco propio por el que se gira, en clientes su tarifa y, en proveedores, la cuenta de gasto. También las series de sus
// documentos en esta empresa. Se guarda con la ficha (PUT /clientes|proveedores/{id}/condiciones).
import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";
import { formatearIban, type FilaCuenta } from "./BancosSujeto";
import { Campo, SelectorMaestro } from "./Ficha";

export type RolCondiciones = "cliente" | "proveedor";

interface CondicionesApi {
  terceroId: string;
  formaPagoId: string | null;
  diasVencimiento: number;
  diasPago: number[];
  cuentaBancariaSujetoId: string | null;
  cuentaBancariaEmpresaId: string | null;
  cuentaGasto: string | null;
  tarifaId: string | null;
  personalizadas: boolean;
}

export interface BancoPropio {
  id: string;
  alias: string;
  iban: string;
  banco: string | null;
  predeterminada: boolean;
  activa: boolean;
}

interface SerieApi {
  tipoDocumento: string;
  prefijo: string;
}

interface AsignacionApi {
  id: string;
  tipoDocumento: string;
  ambito: string;
  terceroId: string | null;
  prefijo: string;
}

/** Cuenta para elegir como cuenta de gasto: del plan de la empresa o del PGC (se da de alta al contabilizar). */
interface CuentaPlan {
  codigo: string;
  nombre: string;
  enPlan?: boolean;
}

/** Documentos que toman la serie del tercero, por rol (los que numeran con su serie si la tiene). */
export const DOCUMENTOS_SERIE: Record<RolCondiciones, { tipo: string; nombre: string }[]> = {
  cliente: [
    { tipo: "PedidoVenta", nombre: "Pedidos de venta" },
    { tipo: "AlbaranVenta", nombre: "Albaranes de venta" },
    { tipo: "Factura", nombre: "Facturas" },
    { tipo: "Rectificativa", nombre: "Facturas rectificativas" },
    { tipo: "Ticket", nombre: "Tickets" },
    { tipo: "DevolucionVenta", nombre: "Devoluciones" },
    { tipo: "ReclamacionVenta", nombre: "Reclamaciones" },
  ],
  proveedor: [
    { tipo: "PedidoCompra", nombre: "Pedidos de compra" },
    { tipo: "AlbaranCompra", nombre: "Albaranes de compra" },
    { tipo: "ReciboCompensacion", nombre: "Recibos de compensación (REAGP)" },
    { tipo: "Autofactura", nombre: "Autofacturas" },
  ],
};

const RUTA: Record<RolCondiciones, string> = { cliente: "clientes", proveedor: "proveedores" };
const AMBITO: Record<RolCondiciones, string> = { cliente: "Cliente", proveedor: "Proveedor" };
const PERMISO: Record<RolCondiciones, string> = { cliente: "cliente.gestionar", proveedor: "gasto.gestionar" };
export const PERMISO_SERIES = "empresa.ajustes";

export interface FormCondiciones {
  formaPagoId: string;
  diasVencimiento: string;
  dias: [string, string, string];
  cuentaSujetoId: string;
  bancoPropioId: string;
  cuentaGasto: string;
  tarifaId: string;
  series: Record<string, string>;
}

const formVacio = (): FormCondiciones => ({
  formaPagoId: "", diasVencimiento: "", dias: ["", "", ""], cuentaSujetoId: "", bancoPropioId: "", cuentaGasto: "", tarifaId: "", series: {},
});

function formDesde(c: CondicionesApi | null, asignaciones: AsignacionApi[]): FormCondiciones {
  const dias = c?.diasPago ?? [];
  return {
    formaPagoId: c?.formaPagoId ?? "",
    diasVencimiento: c && c.diasVencimiento > 0 ? String(c.diasVencimiento) : "",
    dias: [0, 1, 2].map((i) => (dias[i] ? String(dias[i]) : "")) as [string, string, string],
    cuentaSujetoId: c?.cuentaBancariaSujetoId ?? "",
    bancoPropioId: c?.cuentaBancariaEmpresaId ?? "",
    cuentaGasto: c?.cuentaGasto ?? "",
    tarifaId: c?.tarifaId ?? "",
    series: Object.fromEntries(asignaciones.map((a) => [a.tipoDocumento, a.prefijo])),
  };
}

const entero = (v: string) => (/^\d+$/.test(v.trim()) ? Number(v.trim()) : Number.NaN);

/** Error del formulario (o null): días de 0 a 365, días de pago del mes y cuenta de gasto de los grupos 6 o 2. */
export function revisarCondiciones(f: FormCondiciones, rol: RolCondiciones): string | null {
  if (f.diasVencimiento.trim() !== "") {
    const d = entero(f.diasVencimiento);
    if (Number.isNaN(d) || d > 365) return "Los días hasta el vencimiento van de 0 a 365.";
  }
  for (const v of f.dias) {
    if (v.trim() === "") continue;
    const d = entero(v);
    if (Number.isNaN(d) || d < 1 || d > 31) return `El día de ${rol === "cliente" ? "cobro" : "pago"} «${v.trim()}» no es un día del mes (1 a 31).`;
  }
  const gasto = f.cuentaGasto.trim();
  if (rol === "proveedor" && gasto !== "" && !/^[62]\d{2,11}$/.test(gasto)) {
    return "La cuenta de gasto son de 3 a 12 dígitos de los grupos 6 (gastos) o 2 (inmovilizado).";
  }
  return null;
}

/** Cuerpo del PUT de condiciones (la cuenta del tercero solo si sigue entre las suyas). */
export function cuerpoCondiciones(f: FormCondiciones, rol: RolCondiciones, cuentasSujeto: string[]) {
  return {
    formaPagoId: f.formaPagoId || null,
    diasVencimiento: f.diasVencimiento.trim() === "" ? 0 : entero(f.diasVencimiento),
    diasPago: f.dias.filter((d) => d.trim() !== "").map(entero),
    cuentaBancariaSujetoId: f.cuentaSujetoId && cuentasSujeto.includes(f.cuentaSujetoId) ? f.cuentaSujetoId : null,
    cuentaBancariaEmpresaId: f.bancoPropioId || null,
    cuentaGasto: rol === "proveedor" && f.cuentaGasto.trim() !== "" ? f.cuentaGasto.trim() : null,
    ...(rol === "cliente" ? { tarifaId: f.tarifaId || null } : {}),
  };
}

/**
 * Estado de la pestaña «Empresa»: carga las condiciones del tercero en la empresa activa, sus series y las
 * listas para elegir; guarda lo cambiado cuando la ficha ya está guardada.
 */
export function useCondicionesEmpresa(rol: RolCondiciones, terceroId: string | null | undefined, cuentasSujeto: FilaCuenta[]) {
  const [form, setFormInterno] = useState<FormCondiciones>(formVacio);
  const [original, setOriginal] = useState<FormCondiciones>(formVacio);
  const [personalizadas, setPersonalizadas] = useState(false);
  const [bancos, setBancos] = useState<BancoPropio[]>([]);
  const [prefijos, setPrefijos] = useState<Record<string, string[]>>({});
  const [plan, setPlan] = useState<CuentaPlan[]>([]);
  const asignaciones = useRef<AsignacionApi[]>([]);
  const editado = useRef(false);
  const cuentas = useRef<FilaCuenta[]>(cuentasSujeto);
  cuentas.current = cuentasSujeto;
  const puede = sesion.tienePermiso(PERMISO[rol]);
  const puedeSeries = sesion.tienePermiso(PERMISO_SERIES);

  useEffect(() => {
    api.get<BancoPropio[]>("/tesoreria/cuentas-bancarias/opciones").then((b) => setBancos(b ?? [])).catch(() => setBancos([]));
    api.get<SerieApi[]>("/series")
      .then((lista) => {
        const porTipo: Record<string, string[]> = {};
        for (const s of lista ?? []) {
          const actuales = porTipo[s.tipoDocumento] ?? [];
          if (!actuales.includes(s.prefijo)) porTipo[s.tipoDocumento] = [...actuales, s.prefijo].sort();
        }
        setPrefijos(porTipo);
      })
      .catch(() => setPrefijos({}));
    if (rol === "proveedor" && sesion.tienePermiso("contabilidad.leer")) {
      api.get<CuentaPlan[]>("/contabilidad/cuentas-gasto")
        .then((l) => setPlan(l ?? []))
        .catch(() => setPlan([]));
    }
  }, [rol]);

  useEffect(() => {
    editado.current = false;
    if (!terceroId) {
      asignaciones.current = [];
      setPersonalizadas(false);
      setOriginal(formVacio());
      setFormInterno(formVacio());
      return;
    }
    let vigente = true;
    Promise.all([
      api.get<CondicionesApi>(`/${RUTA[rol]}/${terceroId}/condiciones`).catch(() => null),
      api.get<AsignacionApi[]>("/series/asignaciones").catch(() => [] as AsignacionApi[]),
    ]).then(([c, todas]) => {
      if (!vigente) return;
      const suyas = (todas ?? []).filter((a) => a.ambito === AMBITO[rol] && a.terceroId === terceroId);
      asignaciones.current = suyas;
      const f = formDesde(c, suyas);
      setPersonalizadas(!!c?.personalizadas);
      setOriginal(f);
      if (!editado.current) setFormInterno(f);
    });
    return () => {
      vigente = false;
    };
  }, [rol, terceroId]);

  const set = <K extends keyof FormCondiciones>(campo: K, valor: FormCondiciones[K]) => {
    editado.current = true;
    setFormInterno((f) => ({ ...f, [campo]: valor }));
  };
  const setDia = (i: 0 | 1 | 2, valor: string) => {
    editado.current = true;
    setFormInterno((f) => {
      const dias = [...f.dias] as [string, string, string];
      dias[i] = valor;
      return { ...f, dias };
    });
  };
  const setSerie = (tipo: string, prefijo: string) => {
    editado.current = true;
    setFormInterno((f) => ({ ...f, series: { ...f.series, [tipo]: prefijo } }));
  };

  function revisar(): { mensaje: string; pestana: string } | null {
    if (!puede) return null;
    const mensaje = revisarCondiciones(form, rol);
    return mensaje ? { mensaje, pestana: "empresa" } : null;
  }

  /** Guarda las condiciones y las series del tercero ya guardado, si algo cambió. */
  async function guardar(id: string) {
    // Solo las cuentas activas ya guardadas: una que se dio de baja deja de ser la elegida.
    const ids = cuentas.current.filter((c) => c.id && c.activa).map((c) => c.id as string);
    if (puede) {
      const cuerpo = cuerpoCondiciones(form, rol, ids);
      const antes = cuerpoCondiciones(original, rol, ids);
      if (JSON.stringify(cuerpo) !== JSON.stringify(antes)) {
        const guardadas = await api.put<CondicionesApi>(`/${RUTA[rol]}/${id}/condiciones`, cuerpo);
        if (guardadas) setPersonalizadas(guardadas.personalizadas);
      }
    }
    if (puedeSeries) {
      for (const { tipo } of DOCUMENTOS_SERIE[rol]) {
        const quiere = form.series[tipo] ?? "";
        const actual = asignaciones.current.find((a) => a.tipoDocumento === tipo);
        if ((actual?.prefijo ?? "") === quiere) continue;
        if (actual) await api.del(`/series/asignaciones/${actual.id}`);
        asignaciones.current = asignaciones.current.filter((a) => a !== actual);
        if (quiere) {
          const nueva = await api.post<AsignacionApi>("/series/asignaciones", { tipoDocumento: tipo, ambito: AMBITO[rol], terceroId: id, prefijo: quiere });
          if (nueva) asignaciones.current = [...asignaciones.current, nueva];
        }
      }
    }
    setOriginal(form);
    editado.current = false;
  }

  return { rol, form, personalizadas, bancos, prefijos, plan, puede, puedeSeries, set, setDia, setSerie, revisar, guardar };
}

export type EstadoCondicionesEmpresa = ReturnType<typeof useCondicionesEmpresa>;

interface Props {
  estado: EstadoCondicionesEmpresa;
  prefijo: string;
  /** Formas de cobro/pago para elegir. */
  formasPago: Opcion[];
  /** La forma de la ficha (la que vale si aquí no se fija otra). */
  formaFichaId: string;
  /** Las cuentas del tercero (pestaña Bancos): solo las guardadas se pueden elegir. */
  cuentasSujeto: FilaCuenta[];
  /** Solo clientes: las tarifas de venta y la de su ficha (la que vale si aquí no se fija otra). */
  tarifas?: Opcion[];
  tarifaFichaId?: string;
}

/** Pestaña «Empresa»: cobro o pago, bancos, contabilidad (proveedor) y series del tercero en la empresa activa. */
export function PestanaCondicionesEmpresa({ estado, prefijo, formasPago, formaFichaId, cuentasSujeto, tarifas = [], tarifaFichaId }: Props) {
  const { rol, form, bancos, prefijos, plan, puede, puedeSeries } = estado;
  const esCliente = rol === "cliente";
  const empresa = sesion.empresa?.razonSocial ?? "esta empresa";
  const formaFicha = formasPago.find((f) => f.id === formaFichaId)?.nombre;
  const tarifaFicha = tarifas.find((t) => t.id === tarifaFichaId)?.nombre;
  const guardadas = cuentasSujeto.filter((c) => c.id && c.activa);
  const predeterminada = cuentasSujeto.find((c) => c.id && c.activa && (esCliente ? c.predeterminadaCobros : c.predeterminadaPagos));
  const elegidaPerdida = !!form.cuentaSujetoId && cuentasSujeto.length > 0 && !guardadas.some((c) => c.id === form.cuentaSujetoId);
  const diasPago = [...new Set(form.dias.map((d) => d.trim()).filter((d) => /^\d+$/.test(d) && +d >= 1 && +d <= 31).map(Number))].sort((a, b) => a - b);
  const bancoElegido = bancos.find((b) => b.id === form.bancoPropioId);
  // La cuenta elegida o, si es una subcuenta que aún no existe, la cuenta de la que cuelga (se dará de alta al contabilizar).
  const codigoGasto = form.cuentaGasto.trim();
  const cuentaPlan = plan.find((c) => c.codigo === codigoGasto);
  const madreGasto = cuentaPlan || codigoGasto.length <= 3 ? undefined
    : plan.filter((c) => codigoGasto.startsWith(c.codigo)).sort((a, b) => b.codigo.length - a.codigo.length)[0];
  const p = `${prefijo}_emp`;

  return (
    <>
      <h3 className="seccion-ficha">{esCliente ? "Cobro" : "Pago"} en {empresa}</h3>
      <fieldset className="rejilla" disabled={!puede}>
        <Campo etiqueta={esCliente ? "Forma de cobro" : "Forma de pago"} id={`${p}_fpago`}>
          <SelectorMaestro
            id={`${p}_fpago`}
            valor={form.formaPagoId}
            opciones={formasPago}
            onCambio={(v) => estado.set("formaPagoId", v)}
            vacioTexto={formaFicha ? `La de la ficha (${formaFicha})` : "La de la ficha"}
          />
        </Campo>
        <Campo etiqueta="Días hasta el vencimiento" id={`${p}_dias`}>
          <input id={`${p}_dias`} inputMode="numeric" className="num" value={form.diasVencimiento} onChange={(e) => estado.set("diasVencimiento", e.target.value)} />
        </Campo>
        <div className="campo">
          <span className="etiqueta-grupo" id={`${p}_dpago_et`}>{esCliente ? "Días de cobro del mes" : "Días de pago del mes"}</span>
          <div className="grupo-dias" role="group" aria-labelledby={`${p}_dpago_et`}>
            {([0, 1, 2] as const).map((i) => (
              <input
                key={i}
                id={`${p}_dpago${i + 1}`}
                aria-label={`Día ${i + 1}`}
                inputMode="numeric"
                className="num"
                maxLength={2}
                value={form.dias[i]}
                onChange={(e) => estado.setDia(i, e.target.value)}
              />
            ))}
          </div>
        </div>
        {diasPago.length > 0 && (
          <p className="nota-campo nota-fila">
            Cada vencimiento pasa al siguiente día {diasPago.join(", ")} del mes; lo que se {esCliente ? "cobra" : "paga"} al contado no se mueve.
          </p>
        )}
      </fieldset>

      {esCliente && (
        <>
          <h3 className="seccion-ficha">Precios</h3>
          <fieldset className="rejilla" disabled={!puede}>
            <Campo etiqueta="Tarifa" id={`${p}_tarifa`} ancho={3}>
              <SelectorMaestro id={`${p}_tarifa`} valor={form.tarifaId} opciones={tarifas} onCambio={(v) => estado.set("tarifaId", v)}
                vacioTexto={tarifaFicha ? `La de la ficha (${tarifaFicha})` : "La de la ficha"} />
            </Campo>
          </fieldset>
        </>
      )}

      <h3 className="seccion-ficha">Bancos</h3>
      <fieldset className="rejilla" disabled={!puede}>
        <Campo etiqueta={esCliente ? "Cuenta del cliente para cobrarle" : "Cuenta del proveedor para pagarle"} id={`${p}_cuenta`} ancho={3}>
          <select id={`${p}_cuenta`} value={elegidaPerdida ? "" : form.cuentaSujetoId} onChange={(e) => estado.set("cuentaSujetoId", e.target.value)}>
            <option value="">
              {predeterminada ? `La predeterminada (${formatearIban(predeterminada.iban)})` : `La predeterminada para ${esCliente ? "cobros" : "pagos"}`}
            </option>
            {guardadas.map((c) => (
              <option key={c.id} value={c.id}>{formatearIban(c.iban)}{c.entidad ? ` · ${c.entidad}` : ""}</option>
            ))}
          </select>
        </Campo>

        <Campo etiqueta="Banco propio" id={`${p}_banco`} ancho={3}>
          <select id={`${p}_banco`} value={form.bancoPropioId} onChange={(e) => estado.set("bancoPropioId", e.target.value)}>
            <option value="">{esCliente ? "El que se elija al remesar" : "El que se elija al pagar"}</option>
            {bancos.filter((b) => b.activa || b.id === form.bancoPropioId).map((b) => (
              <option key={b.id} value={b.id}>{b.alias} · {b.iban}{b.activa ? "" : " (inactiva)"}</option>
            ))}
          </select>
        </Campo>
        {elegidaPerdida && (
          <p className="nota-campo nota-fila">
            La cuenta que tenía elegida ya no está activa en Bancos: se {esCliente ? "le cobra" : "le paga"} por la predeterminada hasta que elijas otra.
          </p>
        )}
        {bancoElegido && (
          <p className="nota-campo nota-fila">
            {esCliente
              ? `Sus recibos solo se remesan por ${bancoElegido.alias}: en una remesa de otra cuenta quedan fuera, con el motivo.`
              : `Sus pagos salen de ${bancoElegido.alias}.`}
          </p>
        )}
      </fieldset>

      {!esCliente && (
        <>
          <h3 className="seccion-ficha">Contabilidad</h3>
          <fieldset className="rejilla" disabled={!puede}>
            <Campo etiqueta="Cuenta de gasto por defecto" id={`${p}_gasto`} ancho={2}>
              <input id={`${p}_gasto`} className="mono" inputMode="numeric" maxLength={12} list={`${p}_gasto_lista`} value={form.cuentaGasto}
                onChange={(e) => estado.set("cuentaGasto", e.target.value)} />
              <datalist id={`${p}_gasto_lista`}>
                {plan.map((c) => (
                  <option key={c.codigo} value={c.codigo}>{c.nombre}</option>
                ))}
              </datalist>
            </Campo>
            {cuentaPlan && <p className="nota-campo nota-lado">{cuentaPlan.nombre}{cuentaPlan.enPlan === false ? " · se da de alta en el plan al contabilizar" : ""}</p>}
            {madreGasto && <p className="nota-campo nota-lado">Subcuenta de {madreGasto.codigo} · {madreGasto.nombre}: se da de alta al contabilizar</p>}
          </fieldset>
        </>
      )}

      <h3 className="seccion-ficha">Series de sus documentos</h3>
      <table className="tabla-ficha tabla-series">
        <thead>
          <tr>
            <th scope="col">Documento</th>
            <th scope="col">Serie</th>
          </tr>
        </thead>
        <tbody>
          {DOCUMENTOS_SERIE[rol].map(({ tipo, nombre }) => {
            const valor = form.series[tipo] ?? "";
            const opciones = prefijos[tipo] ?? [];
            return (
              <tr key={tipo}>
                <td><label htmlFor={`${p}_serie_${tipo}`}>{nombre}</label></td>
                <td>
                  <select id={`${p}_serie_${tipo}`} value={valor} disabled={!puedeSeries} onChange={(e) => estado.setSerie(tipo, e.target.value)}>
                    <option value="">La de la empresa</option>
                    {opciones.map((o) => (
                      <option key={o} value={o}>{o}</option>
                    ))}
                    {valor && !opciones.includes(valor) && <option value={valor}>{valor}</option>}
                  </select>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </>
  );
}

import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { NombresEnIdiomas } from "../components/NombresEnIdiomas";
import { eur, fecha } from "../lib/format";
import {
  efectoMedio,
  etiquetaMedio,
  MEDIOS,
  pestanaDeErrorForma,
  USOS,
  type FormaPago,
  type MedioPago,
  type SimulacionFormaPago,
  type UsoFormaPago,
} from "../lib/formasPago";
import { hoyIso } from "../lib/hoy";
import { traducidos, type EnIdiomas } from "../lib/idiomas";

/** Cómo vence: en la fecha del documento, en plazos iguales o con un porcentaje por plazo. */
type Modo = "contado" | "plazos" | "tramos";

const MODOS: { valor: Modo; etiqueta: string }[] = [
  { valor: "contado", etiqueta: "Al contado" },
  { valor: "plazos", etiqueta: "Plazos iguales" },
  { valor: "tramos", etiqueta: "Porcentaje por plazo" },
];

const MAX_PLAZOS = 36;

interface FilaTramo {
  dias: string;
  porcentaje: string;
}

/** Todos los campos editables (DatosFormaPago), como texto para los controles. */
export interface FormularioForma {
  codigo: string;
  nombre: string;
  nombreEnIdiomas: EnIdiomas;
  medio: MedioPago;
  uso: UsoFormaPago;
  registrarPagoAutomatico: boolean;
  modo: Modo;
  diasVencimiento: string;
  numeroPlazos: string;
  diasEntrePlazos: string;
  tramos: FilaTramo[];
  finDeMes: boolean;
  diaPagoFijo: string;
}

const numero = (v: string) => Number(v.trim().replace(",", "."));
const conComa = (n: number) => String(n).replace(".", ",");

export function formularioDe(f: FormaPago | null): FormularioForma {
  if (!f) {
    return {
      codigo: "", nombre: "", nombreEnIdiomas: {}, medio: "NoIndicado", uso: "Ambos", registrarPagoAutomatico: false, modo: "plazos",
      diasVencimiento: "30", numeroPlazos: "1", diasEntrePlazos: "30", tramos: [], finDeMes: false, diaPagoFijo: "",
    };
  }
  const tramos = f.tramos ?? [];
  return {
    codigo: f.codigo ?? "",
    nombre: f.nombre,
    nombreEnIdiomas: f.nombreEnIdiomas ?? {},
    medio: f.medio ?? "NoIndicado",
    uso: f.uso ?? "Ambos",
    registrarPagoAutomatico: f.registrarPagoAutomatico,
    modo: !f.generaVencimiento ? "contado" : tramos.length > 0 ? "tramos" : "plazos",
    diasVencimiento: String(f.diasVencimiento),
    numeroPlazos: String(f.numeroPlazos || 1),
    diasEntrePlazos: String(f.numeroPlazos > 1 ? f.diasEntrePlazos : 30),
    tramos: tramos.map((t) => ({ dias: String(t.dias), porcentaje: conComa(t.porcentaje) })),
    finDeMes: f.finDeMes ?? false,
    diaPagoFijo: f.diaPagoFijo ? String(f.diaPagoFijo) : "",
  };
}

/** Tramos de partida al pasar a «porcentaje por plazo»: los plazos iguales que hubiera, con su parte. */
export function tramosDesdePlazos(form: FormularioForma): FilaTramo[] {
  const primero = Math.max(0, Math.trunc(numero(form.diasVencimiento)) || 0);
  const n = Math.min(MAX_PLAZOS, Math.max(2, Math.trunc(numero(form.numeroPlazos)) || 1));
  const entre = Math.max(1, Math.trunc(numero(form.diasEntrePlazos)) || 30);
  const parte = Math.floor(10000 / n) / 100;
  return Array.from({ length: n }, (_, i) => ({
    dias: String(primero + i * entre),
    porcentaje: conComa(i === n - 1 ? Math.round((100 - parte * (n - 1)) * 100) / 100 : parte),
  }));
}

/** Suma de los porcentajes escritos (NaN si alguno no es un número). */
export function sumaTramos(tramos: FilaTramo[]): number {
  return Math.round(tramos.reduce((s, t) => s + numero(t.porcentaje), 0) * 100) / 100;
}

/**
 * Cuerpo para la API. Revisa antes lo que no es un número para decir en qué pestaña está; el resto (rangos,
 * orden de los plazos, que sumen 100) lo valida la API con el mismo mensaje que al facturar.
 */
export function cuerpoForma(form: FormularioForma) {
  const entero = (v: string, que: string) => {
    const n = numero(v);
    if (v.trim() === "" || !Number.isInteger(n)) throw new ErrorFicha(`${que}: escribe un número entero.`, "vencimientos");
    return n;
  };
  const aplazada = form.modo !== "contado";
  const tramos =
    form.modo === "tramos"
      ? form.tramos.map((t, i) => {
          const porcentaje = numero(t.porcentaje);
          if (t.porcentaje.trim() === "" || Number.isNaN(porcentaje)) throw new ErrorFicha(`Plazo ${i + 1}: el porcentaje no es un número.`, "vencimientos");
          return { dias: entero(t.dias, `Plazo ${i + 1}, días`), porcentaje };
        })
      : [];
  if (form.modo === "tramos" && tramos.length < 2) throw new ErrorFicha("Con porcentaje por plazo hacen falta al menos dos plazos.", "vencimientos");
  const dia = form.diaPagoFijo.trim();
  return {
    codigo: form.codigo.trim() || null,
    nombre: form.nombre.trim(),
    nombreEnIdiomas: traducidos(form.nombreEnIdiomas),
    medio: form.medio,
    uso: form.uso,
    registrarPagoAutomatico: form.registrarPagoAutomatico,
    generaVencimiento: aplazada,
    diasVencimiento: form.modo === "plazos" ? entero(form.diasVencimiento, "Días del primer vencimiento") : form.modo === "tramos" ? tramos[0].dias : 0,
    numeroPlazos: form.modo === "plazos" ? entero(form.numeroPlazos, "Número de plazos") : form.modo === "tramos" ? tramos.length : 1,
    diasEntrePlazos: form.modo === "plazos" && numero(form.numeroPlazos) > 1 ? entero(form.diasEntrePlazos, "Días entre plazos") : 0,
    tramos,
    finDeMes: aplazada && form.finDeMes,
    diaPagoFijo: aplazada && dia !== "" ? entero(dia, "Día de pago fijo") : null,
  };
}

interface Props {
  /** La forma de pago a editar; null = alta. */
  forma: FormaPago | null;
  /** Código que tomará una forma nueva si no se escribe otro. */
  siguienteCodigo?: string;
  inicial?: string;
  onCerrar: () => void;
  onGuardado: (forma: FormaPago, mensaje: string) => void;
}

/** Ficha de una forma de pago: datos y medio, vencimientos (plazos o porcentajes) con la prueba de lo que daría. */
export function FichaFormaPago({ forma, siguienteCodigo, inicial, onCerrar, onGuardado }: Props) {
  const [form, setForm] = useState<FormularioForma>(() => formularioDe(forma));
  const [importe, setImporte] = useState("1000");
  const [fechaPrueba, setFechaPrueba] = useState(hoyIso);
  const [simulacion, setSimulacion] = useState<SimulacionFormaPago | null>(null);
  const [errorSimulacion, setErrorSimulacion] = useState("");
  const [ocupado, setOcupado] = useState(false);

  const set = <K extends keyof FormularioForma>(k: K, v: FormularioForma[K]) => setForm((f) => ({ ...f, [k]: v }));
  const setTramo = (i: number, k: keyof FilaTramo, v: string) =>
    setForm((f) => ({ ...f, tramos: f.tramos.map((t, j) => (j === i ? { ...t, [k]: v } : t)) }));

  function cambiarModo(modo: Modo) {
    setForm((f) => ({ ...f, modo, tramos: modo === "tramos" && f.tramos.length < 2 ? tramosDesdePlazos(f) : f.tramos }));
  }
  function anadirTramo() {
    setForm((f) => {
      const ultimo = f.tramos[f.tramos.length - 1];
      const dias = ultimo ? (Math.trunc(numero(ultimo.dias)) || 0) + 30 : 0;
      const resto = Math.max(0, Math.round((100 - sumaTramos(f.tramos)) * 100) / 100);
      return { ...f, tramos: [...f.tramos, { dias: String(dias), porcentaje: conComa(Number.isNaN(resto) ? 0 : resto) }] };
    });
  }
  const quitarTramo = (i: number) => setForm((f) => ({ ...f, tramos: f.tramos.filter((_, j) => j !== i) }));

  // Prueba en vivo: los vencimientos que daría la forma tal como está escrita, con el mismo cálculo que al facturar.
  useEffect(() => {
    let cuerpo: ReturnType<typeof cuerpoForma>;
    try {
      cuerpo = cuerpoForma(form);
    } catch (e) {
      setSimulacion(null);
      setErrorSimulacion(e instanceof Error ? e.message : "");
      return;
    }
    const total = numero(importe);
    if (!(total > 0)) {
      setSimulacion(null);
      setErrorSimulacion("Escribe un importe mayor que cero para probar.");
      return;
    }
    let vigente = true;
    const espera = setTimeout(() => {
      api
        .post<SimulacionFormaPago>("/formas-pago/simulacion", { forma: cuerpo, importe: total, fecha: fechaPrueba || null })
        .then((s) => {
          if (!vigente) return;
          setSimulacion(s);
          setErrorSimulacion("");
        })
        .catch((e: Error) => {
          if (!vigente) return;
          setSimulacion(null);
          setErrorSimulacion(e.message);
        });
    }, 250);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [form, importe, fechaPrueba]);

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("El nombre de la forma de pago es obligatorio.", "datos");
    const cuerpo = cuerpoForma(form);
    try {
      const guardada = forma
        ? await api.put<FormaPago>(`/formas-pago/${forma.id}`, cuerpo)
        : await api.post<FormaPago>("/formas-pago", cuerpo);
      onGuardado(guardada, forma ? `Forma de pago «${guardada.nombre}» guardada.` : `Forma de pago «${guardada.nombre}» creada con el código ${guardada.codigo}.`);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaDeErrorForma(mensaje));
    }
  }

  async function cambiarEstado() {
    if (!forma) return;
    if (forma.activo && !window.confirm(`¿Desactivar «${forma.nombre}»? Deja de ofrecerse en documentos y fichas; los que ya la usan la conservan.`)) return;
    setOcupado(true);
    try {
      if (forma.activo) {
        await api.del(`/formas-pago/${forma.id}`);
        onGuardado({ ...forma, activo: false }, `Forma de pago «${forma.nombre}» desactivada.`);
      } else {
        const reactivada = await api.put<FormaPago>(`/formas-pago/${forma.id}`, { activo: true });
        onGuardado(reactivada, `Forma de pago «${forma.nombre}» activa de nuevo.`);
      }
    } catch (e) {
      window.alert(e instanceof Error ? e.message : "No se pudo cambiar el estado.");
      setOcupado(false);
    }
  }

  const suma = sumaTramos(form.tramos);
  const aplazada = form.modo !== "contado";

  const datos = (
    <div className="rejilla">
      <Campo etiqueta="Código" id="fp_codigo" ancho={1}>
        <input id="fp_codigo" className="mono" maxLength={10} value={form.codigo} placeholder={forma ? undefined : siguienteCodigo} onChange={(e) => set("codigo", e.target.value.toUpperCase())} />
      </Campo>
      <Campo etiqueta="Nombre" id="fp_nombre" ancho={3}>
        <input id="fp_nombre" maxLength={80} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
      </Campo>
      <Campo etiqueta="Uso" id="fp_uso">
        <select id="fp_uso" value={form.uso} onChange={(e) => set("uso", e.target.value as UsoFormaPago)}>
          {USOS.map((u) => (
            <option key={u.valor} value={u.valor}>{u.etiqueta}</option>
          ))}
        </select>
      </Campo>
      <Campo etiqueta="Medio de cobro o pago" id="fp_medio" ancho={3}>
        <select id="fp_medio" value={form.medio} onChange={(e) => set("medio", e.target.value as MedioPago)}>
          {MEDIOS.map((m) => (
            <option key={m.valor} value={m.valor}>{m.etiqueta}</option>
          ))}
        </select>
      </Campo>
      <div className="campo ancho-3 campo-nota">
        <p className="nota-campo" id="fp_medio_efecto">{efectoMedio(form.medio)}</p>
      </div>
      <div className="campo ancho-6 campo-casilla">
        <label className="casilla" htmlFor="fp_auto">
          <input id="fp_auto" type="checkbox" checked={form.registrarPagoAutomatico} onChange={(e) => set("registrarPagoAutomatico", e.target.checked)} />
          Dar por cobrado o pagado al emitir el documento (entra en la caja del día con el medio)
        </label>
      </div>
      {form.uso !== "Pagos" && <NombresEnIdiomas id="fp_nombre" que="Nombre" valor={form.nombreEnIdiomas} maxLength={80} onCambio={(v) => set("nombreEnIdiomas", v)} />}
    </div>
  );

  const vencimientos = (
    <div className="ficha-columnas">
      <div>
        <div className="segmentado separado" role="group" aria-label="Cómo vence">
          {MODOS.map((m) => (
            <button key={m.valor} type="button" className={form.modo === m.valor ? "activo" : ""} aria-pressed={form.modo === m.valor} onClick={() => cambiarModo(m.valor)}>
              {m.etiqueta}
            </button>
          ))}
        </div>

        {form.modo === "plazos" && (
          <div className="rejilla">
            <Campo etiqueta="Días del primer vencimiento" id="fp_dias">
              <input id="fp_dias" inputMode="numeric" className="num" value={form.diasVencimiento} onChange={(e) => set("diasVencimiento", e.target.value)} />
            </Campo>
            <Campo etiqueta="Número de plazos" id="fp_plazos">
              <input id="fp_plazos" inputMode="numeric" className="num" value={form.numeroPlazos} onChange={(e) => set("numeroPlazos", e.target.value)} />
            </Campo>
            {numero(form.numeroPlazos) > 1 && (
              <Campo etiqueta="Días entre plazos" id="fp_entre">
                <input id="fp_entre" inputMode="numeric" className="num" value={form.diasEntrePlazos} onChange={(e) => set("diasEntrePlazos", e.target.value)} />
              </Campo>
            )}
          </div>
        )}

        {form.modo === "tramos" && (
          <>
            <table className="tabla-ficha tabla-desglose" aria-label="Plazos con su porcentaje">
              <thead>
                <tr>
                  <th>Plazo</th>
                  <th>Días desde el documento</th>
                  <th>% del total</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {form.tramos.map((t, i) => (
                  <tr key={i}>
                    <td>{i + 1}</td>
                    <td>
                      <input aria-label={`Días del plazo ${i + 1}`} inputMode="numeric" className="num" value={t.dias} onChange={(e) => setTramo(i, "dias", e.target.value)} />
                    </td>
                    <td>
                      <input aria-label={`Porcentaje del plazo ${i + 1}`} inputMode="decimal" className="num" value={t.porcentaje} onChange={(e) => setTramo(i, "porcentaje", e.target.value)} />
                    </td>
                    <td className="acciones-fila">
                      <button type="button" className="btn small ghost" aria-label={`Quitar el plazo ${i + 1}`} disabled={form.tramos.length <= 2} onClick={() => quitarTramo(i)}>Quitar</button>
                    </td>
                  </tr>
                ))}
                <tr className="fila-total">
                  <td>Suma</td>
                  <td />
                  <td>
                    <span className={`pill ${suma === 100 ? "ok" : "err"}`} id="fp_suma">{Number.isNaN(suma) ? "—" : `${conComa(suma)} %`}</span>
                  </td>
                  <td />
                </tr>
              </tbody>
            </table>
            <div className="pie-lista">
              <button type="button" className="btn small secondary" onClick={anadirTramo} disabled={form.tramos.length >= MAX_PLAZOS}>+ Añadir plazo</button>
            </div>
          </>
        )}

        {aplazada && (
          <div className="rejilla">
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="fp_findemes">
                <input id="fp_findemes" type="checkbox" checked={form.finDeMes} onChange={(e) => set("finDeMes", e.target.checked)} />
                Vence a fin de mes
              </label>
            </div>
            <Campo etiqueta="Día de pago fijo" id="fp_diafijo" ancho={3}>
              <input id="fp_diafijo" inputMode="numeric" className="num" value={form.diaPagoFijo} onChange={(e) => set("diaPagoFijo", e.target.value)} />
            </Campo>
          </div>
        )}
      </div>
      <div className="lado">
        <h3 className="seccion-ficha">Prueba de vencimientos</h3>
        <div className="rejilla">
          <Campo etiqueta="Importe del documento (€)" id="fp_prueba_importe" ancho={3}>
            <input id="fp_prueba_importe" inputMode="decimal" className="num" value={importe} onChange={(e) => setImporte(e.target.value)} />
          </Campo>
          <Campo etiqueta="Fecha del documento" id="fp_prueba_fecha" ancho={3}>
            <input id="fp_prueba_fecha" type="date" value={fechaPrueba} onChange={(e) => setFechaPrueba(e.target.value)} />
          </Campo>
        </div>
        {errorSimulacion && <p className="aviso error" role="status">{errorSimulacion}</p>}
        {simulacion && !errorSimulacion && (
          <table className="tabla-ficha tabla-desglose" aria-label="Vencimientos de prueba">
            <thead>
              <tr>
                <th>Plazo</th>
                <th>Fecha</th>
                <th className="num">%</th>
                <th className="num">Importe</th>
              </tr>
            </thead>
            <tbody>
              {simulacion.vencimientos.map((v) => (
                <tr key={v.numero}>
                  <td>{v.numero}</td>
                  <td>{fecha(v.fecha)}</td>
                  <td className="num">{conComa(v.porcentaje)} %</td>
                  <td className="num">{eur(v.importe)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );

  const titulo = forma ? forma.nombre : "Nueva forma de pago";
  const subtitulo = forma ? (
    <>
      <span className="mono">{forma.codigo || "—"}</span> · {etiquetaMedio(forma.medio)} · {simulacion?.resumenPlazos ?? forma.resumenPlazos}
      {!forma.activo && <span className="pill err marca-baja">Inactiva</span>}
    </>
  ) : simulacion ? (
    <>{simulacion.resumenPlazos}</>
  ) : undefined;

  return (
    <Ficha
      titulo={titulo}
      subtitulo={subtitulo}
      inicial={inicial}
      onCerrar={onCerrar}
      onGuardar={guardar}
      acciones={
        forma ? (
          <button type="button" className="btn small ghost" disabled={ocupado} onClick={cambiarEstado}>
            {forma.activo ? "Desactivar" : "Reactivar"}
          </button>
        ) : undefined
      }
      pestanas={[
        { id: "datos", titulo: "Datos", contenido: datos },
        { id: "vencimientos", titulo: "Vencimientos", contenido: vencimientos },
      ]}
    />
  );
}

import { Fragment, useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { esDeExistencias, variacionDe } from "../lib/cuentasContables";
import {
  finDeMesAnterior, motivoSinValor, nombreMetodo, type ArticuloValorado, type DetalleRegularizacion, type LineaExistencias, type PrevisionExistencias, type Regularizacion,
} from "../lib/existencias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "./DataTable";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const mensajeDe = (e: unknown, sino: string) => (e instanceof Error ? e.message : sino);
const dos = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;

/** Cuenta que se añade a mano: la de unas existencias que no se llevan por almacén. */
interface CuentaAMano { clave: number; cuenta: string; final: string }
let claves = 0;

/**
 * Regularización de existencias: qué valen a una fecha por cada cuenta, frente a lo que hay en libros, el asiento que las
 * iguala y las ya contabilizadas.
 */
export function RegularizacionExistencias({ onContabilizado }: { onContabilizado: () => void }) {
  const toast = useToast();
  const puede = sesion.tienePermiso("contabilidad.gestionar");
  const [aFecha, setAFecha] = useState(finDeMesAnterior);
  const [prevision, setPrevision] = useState<PrevisionExistencias | null>(null);
  const [error, setError] = useState("");
  const [finales, setFinales] = useState<Record<string, string>>({});
  const [aMano, setAMano] = useState<CuentaAMano[]>([]);
  const [historico, setHistorico] = useState<Regularizacion[]>([]);
  const [abierta, setAbierta] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [vuelta, setVuelta] = useState(0);

  useEffect(() => {
    if (!aFecha) return;
    let vigente = true;
    setPrevision(null);
    setError("");
    api.get<PrevisionExistencias>(`/contabilidad/existencias?fecha=${aFecha}`)
      .then((p) => {
        if (!vigente) return;
        setPrevision(p);
        setFinales({});
        setAMano([]);
      })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [aFecha, vuelta]);
  useEffect(() => {
    api.get<Regularizacion[]>("/contabilidad/existencias/regularizaciones").then((l) => setHistorico(Array.isArray(l) ? l : [])).catch(() => setHistorico([]));
  }, [vuelta]);

  const refrescar = useCallback(() => {
    setVuelta((v) => v + 1);
    onContabilizado();
  }, [onContabilizado]);

  const lineas = prevision?.lineas ?? [];
  const final = (l: LineaExistencias) => (finales[l.cuenta] === undefined ? l.final : dos(Number(finales[l.cuenta]) || 0));
  const utiles = aMano.filter((m) => m.cuenta.trim() || m.final.trim());
  const totalInicial = lineas.reduce((t, l) => t + l.inicial, 0);
  const totalCalculado = lineas.reduce((t, l) => t + l.calculado, 0);
  const totalFinal = lineas.reduce((t, l) => t + final(l), 0) + utiles.reduce((t, m) => t + (Number(m.final) || 0), 0);

  // Con algo puesto a mano, que no haya existencias que valorar ya no impide contabilizar: lo comprueba el servidor.
  const impedimento = prevision?.impedimento && !(lineas.length === 0 && utiles.length > 0) ? prevision.impedimento : null;
  const malPuesta = utiles.find((m) => !esDeExistencias(m.cuenta.trim()) || lineas.some((l) => l.cuenta === m.cuenta.trim()) || !m.final.trim());

  async function contabilizar() {
    if (malPuesta) {
      const c = malPuesta.cuenta.trim();
      toast(!esDeExistencias(c) ? `«${c}» no es una cuenta de existencias del grupo 3 (300, 310, 350…).`
        : !malPuesta.final.trim() ? `Indica el importe de la cuenta ${c}.` : `La cuenta ${c} ya está en la lista. Modifica su importe.`, "err");
      return;
    }
    const ajustes = [
      ...lineas.filter((l) => final(l) !== l.calculado).map((l) => ({ cuenta: l.cuenta, final: final(l) })),
      ...utiles.map((m) => ({ cuenta: m.cuenta.trim(), final: dos(Number(m.final)) })),
    ];
    if (!window.confirm(`¿Contabilizar la regularización de existencias a ${fecha(aFecha)}? Saldo resultante en libros: ${eur(totalFinal)}.`)) return;
    setOcupado(true);
    try {
      const r = await api.post<DetalleRegularizacion>("/contabilidad/existencias", { fecha: aFecha, ajustes });
      toast(`Existencias regularizadas en el asiento ${r.regularizacion.asientoNumero}.`, "ok");
      refrescar();
    } catch (e) {
      toast(mensajeDe(e, "No se han podido regularizar."), "err");
    } finally {
      setOcupado(false);
    }
  }

  const columnas: Columna<Regularizacion>[] = [
    { clave: "fecha", titulo: "Fecha", render: (r) => <strong>{fecha(r.fecha)}</strong> },
    { clave: "metodo", titulo: "Valoradas por", filtro: "opciones", render: (r) => nombreMetodo(r.metodo) },
    { clave: "inicial", titulo: "Saldo en libros", numerica: true, valor: (r) => r.inicial, render: (r) => eur(r.inicial) },
    { clave: "final", titulo: "Valor de existencias", numerica: true, valor: (r) => r.final, render: (r) => eur(r.final) },
    { clave: "variacion", titulo: "Variación", numerica: true, valor: (r) => r.final - r.inicial, render: (r) => eur(r.final - r.inicial) },
    { clave: "asiento", titulo: "Asiento", render: (r) => <span className="mono">{r.asientoNumero}</span> },
    {
      clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => r.estado,
      render: (r) => <span className={r.estado === "Anulada" ? "pill err" : "pill"}>{r.estado === "Anulada" ? `Anulada (asiento ${r.anulacionNumero})` : r.estado}</span>,
    },
  ];
  const ultima = historico.find((r) => r.estado === "Contabilizada");

  return (
    <>
      <section className="tarjeta-lista tarjeta-seccion existencias">
        <div className="cabecera-tarjeta en-linea">
          <Campo etiqueta="Existencias a" id="ex_fecha">
            <input id="ex_fecha" type="date" value={aFecha} onChange={(e) => setAFecha(e.target.value)} />
          </Campo>
          {prevision && <span className="muted">Valoradas por {nombreMetodo(prevision.metodo)}</span>}
          {puede && prevision && (
            <span className="acciones-cabecera">
              <button type="button" className="btn small secondary" onClick={() => setAMano((m) => [...m, { clave: ++claves, cuenta: "", final: "" }])}>+ Otra cuenta</button>
              <button type="button" className="btn small" disabled={!!impedimento || ocupado} onClick={contabilizar}>{ocupado ? "Contabilizando…" : "Contabilizar"}</button>
            </span>
          )}
        </div>
        {error && <p className="aviso error" role="alert">{error}</p>}
        {impedimento && <p className="aviso" role="status">{impedimento}</p>}
        {prevision?.avisos.map((a) => <p key={a} className="aviso">{a}</p>)}
        {!prevision && !error && <p className="vacio-ficha">Calculando…</p>}
        {prevision && (lineas.length > 0 || aMano.length > 0) && (
          <TablaExistencias etiqueta="Existencias por cuenta" lineas={lineas} articulos={prevision.articulos}
            final={(l) => (puede && !impedimento ? (
              <input type="number" step="0.01" min="0" className="num" aria-label={`Saldo final de la cuenta ${l.cuenta}`} value={finales[l.cuenta] ?? String(l.final)}
                onChange={(e) => setFinales((f) => ({ ...f, [l.cuenta]: e.target.value }))} />
            ) : eur(l.final))}
            variacion={(l) => final(l) - l.inicial} totales={{ inicial: totalInicial, calculado: totalCalculado, final: totalFinal }}
            extra={aMano.map((m) => (
              <tr key={m.clave}>
                <td>
                  <input className="mono" inputMode="numeric" maxLength={12} aria-label="Cuenta de existencias" value={m.cuenta}
                    onChange={(e) => setAMano((l) => l.map((x) => (x.clave === m.clave ? { ...x, cuenta: e.target.value } : x)))} />
                </td>
                <td className="mono" data-titulo="Contra">{esDeExistencias(m.cuenta.trim()) ? variacionDe(m.cuenta.trim()) : ""}</td>
                <td className="num" />
                <td className="num" />
                <td className="num" data-titulo="Saldo final">
                  <input type="number" step="0.01" min="0" className="num" aria-label={`Saldo final de la cuenta ${m.cuenta || "nueva"}`} value={m.final}
                    onChange={(e) => setAMano((l) => l.map((x) => (x.clave === m.clave ? { ...x, final: e.target.value } : x)))} />
                </td>
                <td className="num">{m.final.trim() ? eur(Number(m.final)) : ""}</td>
                <td className="acciones-fila">
                  <button type="button" className="btn small ghost" onClick={() => setAMano((l) => l.filter((x) => x.clave !== m.clave))}>Quitar</button>
                </td>
              </tr>
            ))} />
        )}
      </section>

      {historico.length > 0 && (
        <>
          <h2 className="titulo-lista">Regularizaciones</h2>
          <div className="tarjeta-lista">
            <DataTable nombres={["regularización", "regularizaciones"]} exportarComo="regularizaciones-de-existencias" columnas={columnas} filas={historico} claveFila={(r) => r.id} onFila={(r) => setAbierta(r.id)} />
          </div>
        </>
      )}
      {abierta && (
        <DetalleModal id={abierta} seAnula={puede && ultima?.id === abierta} onCerrar={() => setAbierta(null)}
          onAnulada={(r) => {
            setAbierta(null);
            toast(`Regularización a ${fecha(r.fecha)} anulada con el asiento ${r.anulacionNumero}.`, "ok");
            refrescar();
          }} />
      )}
    </>
  );
}

interface PropsTabla {
  etiqueta: string;
  lineas: LineaExistencias[];
  articulos: ArticuloValorado[];
  final: (l: LineaExistencias) => React.ReactNode;
  variacion: (l: LineaExistencias) => number;
  totales: { inicial: number; calculado: number; final: number };
  extra?: React.ReactNode;
}

/** Cada cuenta de existencias con su saldo, lo que vale el almacén y lo que queda; al desplegarla, sus artículos. */
function TablaExistencias({ etiqueta, lineas, articulos, final, variacion, totales, extra }: PropsTabla) {
  const [desplegadas, setDesplegadas] = useState<Set<string>>(new Set());
  const alternar = (cuenta: string) =>
    setDesplegadas((d) => {
      const n = new Set(d);
      if (!n.delete(cuenta)) n.add(cuenta);
      return n;
    });
  return (
    <table className="tabla-ficha tabla-existencias" aria-label={etiqueta}>
      <thead>
        <tr>
          <th>Cuenta</th>
          <th>Contra</th>
          <th className="num">En libros</th>
          <th className="num">Válido el almacén</th>
          <th className="num">Saldo final</th>
          <th className="num">Variación</th>
          <th />
        </tr>
      </thead>
      <tbody>
        {lineas.map((l) => (
          <Fragment key={l.cuenta}>
            <tr>
              <td><span className="mono">{l.cuenta}</span> {l.nombre}</td>
              <td className="mono" data-titulo="Contra" title={l.nombreVariacion}>{l.cuentaVariacion}</td>
              <td className="num" data-titulo="En libros">{eur(l.inicial)}</td>
              <td className="num" data-titulo="Válido el almacén">{eur(l.calculado)}</td>
              <td className="num" data-titulo="Saldo final">{final(l)}</td>
              <td className="num" data-titulo="Variación"><strong>{eur(variacion(l))}</strong></td>
              <td className="acciones-fila">
                {l.articulos > 0 && (
                  <button type="button" className="btn small ghost" aria-expanded={desplegadas.has(l.cuenta)} onClick={() => alternar(l.cuenta)}>
                    {desplegadas.has(l.cuenta) ? "Ocultar" : "Ver"} {l.articulos === 1 ? "1 artículo" : `${l.articulos} artículos`}
                  </button>
                )}
              </td>
            </tr>
            {desplegadas.has(l.cuenta) && (
              <tr className="fila-detalle">
                <td colSpan={7}>
                  <table className="tabla-ficha" aria-label={`Artículos de la cuenta ${l.cuenta}`}>
                    <thead>
                      <tr><th>Código</th><th>Artículo</th><th className="num">Cantidad</th><th className="num">Coste</th><th className="num">Valor</th><th /></tr>
                    </thead>
                    <tbody>
                      {articulos.filter((a) => a.cuenta === l.cuenta).map((a) => (
                        <tr key={a.productoId}>
                          <td className="mono">{a.referencia}</td>
                          <td>{a.nombre}</td>
                          <td className="num" data-titulo="Cantidad">{cantidad(a.cantidad)}</td>
                          <td className="num" data-titulo="Coste">{eurPrecio(a.costeUnitario)}</td>
                          <td className="num" data-titulo="Valor">{eur(a.valor)}</td>
                          <td>{motivoSinValor(a) && <span className="pill warn">{motivoSinValor(a)}</span>}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </td>
              </tr>
            )}
          </Fragment>
        ))}
        {extra}
      </tbody>
      <tfoot>
        <tr>
          <td colSpan={2}><strong>Total</strong></td>
          <td className="num" data-titulo="En libros"><strong>{eur(totales.inicial)}</strong></td>
          <td className="num" data-titulo="Válido el almacén"><strong>{eur(totales.calculado)}</strong></td>
          <td className="num" data-titulo="Saldo final"><strong>{eur(totales.final)}</strong></td>
          <td className="num" data-titulo="Variación"><strong>{eur(totales.final - totales.inicial)}</strong></td>
          <td />
        </tr>
      </tfoot>
    </table>
  );
}

/** Una regularización ya contabilizada: con qué se calculó y, si es la última, su anulación. */
function DetalleModal({ id, seAnula, onAnulada, onCerrar }: { id: string; seAnula: boolean; onAnulada: (r: Regularizacion) => void; onCerrar: () => void }) {
  const [detalle, setDetalle] = useState<DetalleRegularizacion | null>(null);
  const [error, setError] = useState("");
  const [ocupado, setOcupado] = useState(false);
  useEffect(() => {
    api.get<DetalleRegularizacion>(`/contabilidad/existencias/regularizaciones/${id}`).then(setDetalle).catch((e: Error) => setError(e.message));
  }, [id]);

  async function anular() {
    if (!detalle || !window.confirm(`¿Anular la regularización a ${fecha(detalle.regularizacion.fecha)}? Se generará el asiento contrario con la misma fecha.`)) return;
    setOcupado(true);
    try {
      onAnulada((await api.post<DetalleRegularizacion>(`/contabilidad/existencias/regularizaciones/${id}/anular`, {})).regularizacion);
    } catch (e) {
      setError(mensajeDe(e, "No se ha podido anular."));
      setOcupado(false);
    }
  }

  const r = detalle?.regularizacion;
  return (
    <Modal titulo={r ? `Existencias a ${fecha(r.fecha)} · asiento ${r.asientoNumero}` : "Regularización de existencias"} ancho={1000} onCerrar={onCerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!r && !error && <p className="vacio-ficha">Cargando…</p>}
      {detalle && r && (
        <>
          <div className="cabecera-tarjeta en-linea">
            <span className="muted">Valoradas por {nombreMetodo(r.metodo)}</span>
            {r.estado === "Anulada" && <span className="pill err">Anulada con el asiento {r.anulacionNumero}</span>}
            {seAnula && r.estado === "Contabilizada" && (
              <span className="acciones-cabecera"><button type="button" className="btn small danger" disabled={ocupado} onClick={anular}>{ocupado ? "Anulando…" : "Anular"}</button></span>
            )}
          </div>
          <TablaExistencias etiqueta="Existencias regularizadas" lineas={detalle.lineas} articulos={detalle.articulos} final={(l) => eur(l.final)} variacion={(l) => l.final - l.inicial}
            totales={{ inicial: r.inicial, calculado: detalle.lineas.reduce((t, l) => t + l.calculado, 0), final: r.final }} />
        </>
      )}
    </Modal>
  );
}

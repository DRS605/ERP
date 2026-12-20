import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { periodo, type LiquidacionComisiones, type Periodo, type ResumenPendiente } from "../lib/comisiones";
import type { Comercial } from "../lib/comerciales";
import { DetalleLiquidacion, SelectorPeriodo, TablaLiquidaciones } from "../components/LiquidacionesComisiones";
import { FichaEnPagina } from "../components/Ficha";
import { FichaComercial } from "./FichaComercial";

const porcentaje = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 2 })} %`;

/** Ficha del comercial abierta en su pestaña Liquidaciones, con el periodo de la pantalla. */
interface FichaAbierta {
  comercial: Comercial;
  periodo: Periodo;
  apertura: number;
}

/**
 * Comisiones: lo pendiente de liquidar a cada comercial en el periodo (con «Liquidar», que abre su ficha en la pestaña
 * Liquidaciones, a página completa en esta misma pantalla, y al cerrarla vuelve aquí con todo al día) y todas las
 * liquidaciones de la empresa, con su detalle, impreso y anulación.
 */
export function Comisiones() {
  const toast = useToast();
  const [p, setP] = useState<Periodo>(periodo("mes"));
  const [resumen, setResumen] = useState<ResumenPendiente | null>(null);
  const [lista, setLista] = useState<LiquidacionComisiones[] | null>(null);
  const [error, setError] = useState("");
  const [abierta, setAbierta] = useState<string | null>(null);
  const [ficha, setFicha] = useState<FichaAbierta | null>(null);
  const [verAnuladas, setVerAnuladas] = useState(false);

  const cargarResumen = useCallback(() => {
    if (!p.desde || !p.hasta || p.hasta < p.desde) return;
    api.get<ResumenPendiente>(`/comisiones/pendiente?desde=${p.desde}&hasta=${p.hasta}`)
      .then((r) => { setResumen(r ?? null); setError(""); })
      .catch((e: Error) => setError(e.message));
  }, [p.desde, p.hasta]);
  const cargarLista = useCallback(() => {
    api.get<LiquidacionComisiones[]>("/comisiones/liquidaciones").then((r) => setLista(r ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargarResumen, [cargarResumen]);
  useEffect(cargarLista, [cargarLista]);

  const refrescar = () => {
    cargarResumen();
    cargarLista();
  };

  function liquidar(comercialId: string) {
    api.get<Comercial>(`/comerciales/${comercialId}`)
      .then((c) => c && setFicha((f) => ({ comercial: c, periodo: p, apertura: (f?.apertura ?? 0) + 1 })))
      .catch((e: Error) => toast(e.message || "No se pudo abrir la ficha.", "err"));
  }

  const anuladas = (lista ?? []).filter((l) => l.estado === "Anulada").length;
  const visibles = (lista ?? []).filter((l) => verAnuladas || l.estado !== "Anulada");
  const emitidasPeriodo = (lista ?? []).filter((l) => l.estado === "Emitida" && l.fecha >= p.desde && l.fecha <= p.hasta);
  const liquidadoPeriodo = emitidasPeriodo.reduce((s, l) => s + l.importe, 0);

  if (ficha)
    return (
      <FichaEnPagina>
        <FichaComercial
          key={ficha.apertura}
          comercial={ficha.comercial}
          pestana="liquidaciones"
          periodoLiquidacion={ficha.periodo}
          onCerrar={() => {
            setFicha(null);
            refrescar();
          }}
          onGuardado={(_, mensaje) => {
            setFicha(null);
            toast(mensaje, "ok");
            refrescar();
          }}
          onCambio={refrescar}
        />
      </FichaEnPagina>
    );

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Comisiones</h1>
      </div>
      <SelectorPeriodo valor={p} onCambio={setP} prefijo="com" />
      {error && <p className="aviso error" role="alert">{error}</p>}

      <section className="tarjeta-lista tarjeta-seccion">
        <div className="cabecera-tarjeta">
          <h2>Pendiente de liquidar</h2>
          {resumen && (
            <div className="resumen-comisiones">
              <div><strong>{eur(resumen.importe)}</strong>pendiente en el periodo</div>
              <div><strong>{eur(liquidadoPeriodo)}</strong>liquidado con fecha del periodo ({emitidasPeriodo.length})</div>
            </div>
          )}
        </div>
        {resumen === null && !error && <p className="vacio-ficha">Cargando…</p>}
        {resumen && resumen.comerciales.length === 0 && <p className="vacio-ficha">Ningún comercial tiene comisiones pendientes en este periodo.</p>}
        {resumen && resumen.comerciales.length > 0 && (
          <table className="tabla-ficha" aria-label="Pendiente por comercial">
            <thead>
              <tr>
                <th>Código</th>
                <th>Comercial</th>
                <th>Clase</th>
                <th>Gana la comisión</th>
                <th className="num">Comisión general</th>
                <th className="num">Facturas</th>
                <th className="num">Base de venta</th>
                <th className="num">Pendiente</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {resumen.comerciales.map((c) => (
                <tr key={c.comercialId}>
                  <td className="mono">{c.codigo ?? "—"}</td>
                  <td>
                    {c.comercial}
                    {!c.activo && <span className="pill err">De baja</span>}
                  </td>
                  <td><span className="pill">{c.tipo}</span></td>
                  <td>{c.devengo === "AlCobrar" ? "Al cobrar" : "Al facturar"}</td>
                  <td className="num">{porcentaje(c.comisionPorcentaje)}</td>
                  <td className="num">{c.numFacturas}</td>
                  <td className="num">{eur(c.baseVenta)}</td>
                  <td className="num"><strong>{eur(c.importe)}</strong></td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small secondary" aria-label={`Liquidar a ${c.comercial}`} onClick={() => liquidar(c.comercialId)}>Liquidar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section className="tarjeta-lista tarjeta-seccion">
        <div className="cabecera-tarjeta en-linea">
          <h2>Liquidaciones</h2>
          {anuladas > 0 && (
            <button type="button" className={verAnuladas ? "btn small ghost" : "btn small secondary"} aria-pressed={verAnuladas} onClick={() => setVerAnuladas((v) => !v)}>
              {verAnuladas ? "Mostrando anuladas" : "Incluir anuladas"} <span className="cuenta">{anuladas}</span>
            </button>
          )}
        </div>
        {lista && visibles.length === 0 && <p className="vacio-ficha">Aún no hay liquidaciones de comisiones.</p>}
        {visibles.length > 0 && (
          <TablaLiquidaciones lista={visibles} abierta={abierta} onAbrir={(id) => setAbierta((a) => (a === id ? null : id))} conComercial etiqueta="Liquidaciones de comisiones" />
        )}
        {abierta && <DetalleLiquidacion key={abierta} id={abierta} onCambio={refrescar} onCerrar={() => setAbierta(null)} />}
      </section>
    </div>
  );
}

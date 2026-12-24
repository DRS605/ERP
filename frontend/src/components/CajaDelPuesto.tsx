import { useCallback, useEffect, useState } from "react";
import { cajasEnUso, type Caja, type TurnoCaja } from "../lib/cajas";
import { api } from "../lib/cliente";
import { eur, fechaHora } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import { useToast } from "../lib/toast";
import { AbrirCaja, ApunteDeCaja, CerrarCaja, CorregirFondo } from "./DialogosCaja";
import { Modal } from "./Modal";
import { Arqueo, Cajon } from "./TurnoDeCaja";

/** Antes de vender: en cuál se está y, si está cerrada, abrirla. */
export function CajaCerrada({ caja, cajas, onElegir, onAbierta }: { caja: Caja | null; cajas: Caja[]; onElegir: (id: string | null) => void; onAbierta: (caja: Caja) => void }) {
  const [abrir, setAbrir] = useState(false);
  const enUso = cajasEnUso(cajas);
  return (
    <div className="caja-cerrada">
      <section aria-label="Caja">
        {caja ? (
          <>
            <h1>La caja «{caja.nombre}» está cerrada</h1>
            {caja.ultimoCierre && <p>Se cerró el {fechaHora(caja.ultimoCierre)} y se dejaron {eur(caja.fondoPropuesto)}.</p>}
            <p className="acciones">
              <button type="button" className="btn" autoFocus onClick={() => setAbrir(true)}>Abrir la caja</button>
              {enUso.length > 1 && <button type="button" className="btn secondary" onClick={() => onElegir(null)}>Usar otra</button>}
            </p>
          </>
        ) : (
          <>
            <h1>¿En qué caja se cobra aquí?</h1>
            <ul>
              {enUso.map((c) => (
                <li key={c.id}><button type="button" onClick={() => onElegir(c.id)}><strong>{c.nombre}</strong><span className="dato-menor">{c.turno ? `Abierta por ${c.turno.abiertoPor}` : "Cerrada"}</span></button></li>
              ))}
            </ul>
            <p className="nota-campo">Se recuerda en este puesto.</p>
          </>
        )}
      </section>
      {abrir && caja && <AbrirCaja caja={caja} onCerrar={() => setAbrir(false)} onHecho={(c) => { setAbrir(false); onAbierta(c); }} />}
    </div>
  );
}

/** Cómo va la caja, y lo que se hace con ella mientras se vende: apuntar lo que entra y sale, y cerrarla. */
export function LaCaja({ caja, otras, onCambio, onOtra, onCerrar }: { caja: Caja; otras: boolean; onCambio: () => void; onOtra: () => void; onCerrar: () => void }) {
  const toast = useToast();
  const [turno, setTurno] = useState<TurnoCaja | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<"apunte" | "fondo" | "cerrar" | null>(null);
  const leer = useCallback(() => api.get<TurnoCaja>(`/cajas/${caja.id}/turno`).then(setTurno).catch((e: Error) => setError(e.message)), [caja.id]);
  useEffect(() => { void leer(); }, [leer]);
  const hecho = (t: TurnoCaja) => { setTurno(t); setDialogo(null); onCambio(); };

  if (dialogo === "apunte") return <ApunteDeCaja cajaId={caja.id} onCerrar={() => setDialogo(null)} onHecho={hecho} />;
  if (dialogo === "fondo" && turno) return <CorregirFondo turno={turno} onCerrar={() => setDialogo(null)} onHecho={hecho} />;
  if (dialogo === "cerrar") return <CerrarCaja caja={caja} onCerrar={() => setDialogo(null)} onHecho={() => { onCambio(); onCerrar(); }} />;

  return (
    <Modal conEscape titulo={`Caja «${caja.nombre}»`} ancho={620} onCerrar={onCerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!turno && !error && <p className="muted">Cargando…</p>}
      {turno && (
        <>
          <p>La abrió {turno.abiertoPor} el {fechaHora(turno.abiertoEn)}.</p>
          {caja.turno?.convieneRetirar && <p className="aviso" role="note">Hay más efectivo del que se quiere tener en el cajón ({eur(caja.efectivoMaximo ?? 0)}): conviene llevar una parte al banco.</p>}
          <Arqueo turno={turno} />
          <h3 className="seccion-ficha">Dinero del cajón</h3>
          <Cajon turno={turno} onQuitar={(id) => void api.del<TurnoCaja>(`/cajas/${caja.id}/turno/apuntes/${id}`).then((t) => (t ? hecho(t) : leer())).catch((e: Error) => toast(e.message, "err"))} />
          <div className="pie-modal pie-caja">
            {otras && <button type="button" className="btn small terciario" onClick={onOtra}>Usar otra caja</button>}
            <button type="button" className="btn small terciario" onClick={() => setDialogo("fondo")}>Corregir el fondo</button>
            {!turno.aCiegas && <button type="button" className="btn small terciario" onClick={() => void imprimirRollo(turno.id, "cierre").catch((e: Error) => toast(e.message, "err"))}>Imprimir</button>}
            <button type="button" className="btn small secondary" onClick={() => setDialogo("apunte")}>Entrada o salida</button>
            <button type="button" className="btn small" onClick={() => setDialogo("cerrar")}>Cerrar la caja</button>
          </div>
        </>
      )}
    </Modal>
  );
}

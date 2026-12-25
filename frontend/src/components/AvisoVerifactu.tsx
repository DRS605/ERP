import { useEffect, useState } from "react";
import { useLocation } from "react-router-dom";
import { api } from "../lib/cliente";
import { fecha, fechaHora } from "../lib/format";
import { cuantosRegistros, type AvisoVerifactu as Aviso } from "../lib/verifactu";
import { Enlace } from "./Enlace";

const CADA = 60_000;

/**
 * A la vista en todas las pantallas mientras haya registros de facturación sin remitir por una incidencia, por corregir o un certificado por caducar
 * (Orden HAC/1177/2024, art. 16). `activo` dice si la empresa remite sus registros a la AEAT.
 */
export function AvisoVerifactu({ empresaId, activo }: { empresaId?: string; activo: boolean }) {
  const { pathname } = useLocation();
  const [aviso, setAviso] = useState<Aviso | null>(null);
  // Se vuelve a mirar al cambiar de pantalla: después de emitir o de corregir, lo que dice ha cambiado.
  const pantalla = pathname.split("/")[1];
  useEffect(() => {
    if (!activo) {
      setAviso(null);
      return;
    }
    let vigente = true;
    const mirar = () => void api.get<Aviso | undefined>("/verifactu/aviso").then((a) => vigente && setAviso(a ?? null)).catch(() => undefined);
    mirar();
    const reloj = setInterval(mirar, CADA);
    return () => {
      vigente = false;
      clearInterval(reloj);
    };
  }, [empresaId, activo, pantalla]);
  if (!aviso) return null;
  const caducado = !!aviso.certificadoHasta && new Date(aviso.certificadoHasta).getTime() <= Date.now();
  return (
    <div className="aviso-permanente" role="status" aria-label="VERI*FACTU">
      <strong>VERI*FACTU</strong>
      {aviso.pendientes > 0 && <span>{cuantosRegistros(aviso.pendientes)} sin remitir a la AEAT{aviso.desde && ` desde el ${fechaHora(aviso.desde)}`}.{aviso.incidencia && ` ${aviso.incidencia}`}</span>}
      {aviso.porCorregir > 0 && <span>{cuantosRegistros(aviso.porCorregir)} por corregir.</span>}
      {aviso.certificadoHasta && !(aviso.pendientes > 0 && caducado) && <span>El certificado electrónico {caducado ? "caducó" : "caduca"} el {fecha(aviso.certificadoHasta)}.</span>}
      <Enlace a={aviso.pendientes === 0 && aviso.porCorregir > 0 ? "/verifactu?situacion=PorCorregir" : aviso.pendientes === 0 ? "/verifactu?vista=configuracion" : "/verifactu"}>Revisar</Enlace>
    </div>
  );
}

import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { nombreTipoCuenta, RUTA_CUENTAS, type CuentaBancaria } from "../lib/cuentasBancarias";
import { eur, fechaHora } from "../lib/format";
import { formatearIban } from "../lib/iban";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaCuentaBancaria } from "./FichaCuentaBancaria";

/** Las cuentas bancarias y pólizas de la empresa. Cada una se abre a página completa (/cuentas-bancarias/{id}). */
export function CuentasBancarias() {
  const toast = useToast();
  const [cuentas, setCuentas] = useState<CuentaBancaria[] | null>(null);
  const [error, setError] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const leer = useCallback(() => {
    api.get<CuentaBancaria[]>(RUTA_CUENTAS).then((l) => setCuentas(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(leer, [leer]);
  // La lista no trae el acreedor ni el saldo contable: la ficha se lee entera.
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<CuentaBancaria>(cuentas, { cargar: (id) => api.get<CuentaBancaria>(`${RUTA_CUENTAS}/${id}`), completar: (c) => api.get<CuentaBancaria>(`${RUTA_CUENTAS}/${c.id}`), alFallar: (m) => toast(m, "err") });
  const filas = useMemo(() => (cuentas ?? []).filter((c) => verBajas || c.activa), [cuentas, verBajas]);
  const bajas = (cuentas ?? []).filter((c) => !c.activa).length;
  const siguiente = String((cuentas ?? []).reduce((n, c) => Math.max(n, Number(c.codigo) || 0), 0) + 1).padStart(2, "0");

  const columnas: Columna<CuentaBancaria>[] = [
    { clave: "codigo", titulo: "Código", valor: (c) => c.codigo, render: (c) => <span className="mono">{c.codigo}</span> },
    { clave: "alias", titulo: "Cuenta", valor: (c) => c.alias, render: (c) => <><strong>{c.alias}</strong>{c.predeterminada && <span className="pill ok marca-baja">Predeterminada</span>}{!c.activa && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (c) => nombreTipoCuenta(c.tipo), render: (c) => nombreTipoCuenta(c.tipo) },
    { clave: "banco", titulo: "Entidad", filtro: "opciones", valor: (c) => c.banco ?? "", render: (c) => c.banco },
    { clave: "iban", titulo: "IBAN", valor: (c) => formatearIban(c.iban), render: (c) => <span className="mono entero">{formatearIban(c.iban)}</span> },
    { clave: "subcuenta", titulo: "Cuenta contable", valor: (c) => c.subcuenta ?? "", render: (c) => <span className="mono">{c.subcuenta}</span> },
    { clave: "calculado", titulo: "Saldo", numerica: true, suma: (t) => eur(t), valor: (c) => c.saldoCalculado ?? 0, render: (c) => <strong>{eur(c.saldoCalculado ?? 0)}</strong> },
    { clave: "saldo", titulo: "Saldo del banco", numerica: true, suma: (t) => eur(t), valor: (c) => c.saldoActual, render: (c) => <>{eur(c.saldoActual)}{c.saldoActualizadoEn && <span className="dato-menor">{fechaHora(c.saldoActualizadoEn)}</span>}</> },
  ];
  const tabla = useTabla(columnas, filas);

  return (
    <>
      <RutaFicha base="/cuentas-bancarias" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCuentaBancaria key={ficha.apertura} cuenta={ficha.registro} siguienteCodigo={siguiente} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar} onCambio={leer}
            onGuardado={(mensaje) => { cerrar(); toast(mensaje, "ok"); leer(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Cuentas bancarias</h1>
            <div className="acciones-lista">
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>{verBajas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{bajas}</span></button>
              )}
              <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva cuenta</button>
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {cuentas === null && !error && <p className="muted">Cargando…</p>}
          {cuentas && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["cuenta", "cuentas"]} exportarComo="cuentas-bancarias" claveFila={(c) => c.id} onFila={(c) => abrir(c)} vacio="No hay cuentas bancarias." />
            </div>
          )}
        </div>
      )}
    </>
  );
}

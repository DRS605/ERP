import { NavLink, Outlet } from "react-router-dom";
import { useState } from "react";
import { useAuth } from "../lib/auth";

const NAV: { a: string; etiqueta: string }[] = [
  { a: "/inicio", etiqueta: "Inicio" },
  { a: "/clientes", etiqueta: "Clientes" },
  { a: "/proveedores", etiqueta: "Proveedores" },
  { a: "/acreedores", etiqueta: "Acreedores" },
  { a: "/comerciales", etiqueta: "Comerciales" },
  { a: "/comisiones", etiqueta: "Comisiones" },
  { a: "/transportistas", etiqueta: "Transportistas" },
  { a: "/zonas-reparto", etiqueta: "Zonas de reparto" },
  { a: "/tipos-tercero", etiqueta: "Tipos de tercero" },
  { a: "/agricultores", etiqueta: "Agricultores" },
  { a: "/familias", etiqueta: "Familias" },
  { a: "/productos", etiqueta: "Artículos" },
  { a: "/tarifas", etiqueta: "Tarifas" },
  { a: "/caracteristicas", etiqueta: "Características" },
  { a: "/formas-pago", etiqueta: "Formas de pago" },
  { a: "/centros-coste", etiqueta: "Centros de coste" },
  { a: "/series", etiqueta: "Series" },
  { a: "/divisas", etiqueta: "Divisas" },
  { a: "/usuarios", etiqueta: "Usuarios" },
  { a: "/roles", etiqueta: "Roles" },
  { a: "/actividades", etiqueta: "Actividades" },
  { a: "/presupuestos", etiqueta: "Presupuestos" },
  { a: "/pedidos-venta", etiqueta: "Pedidos de venta" },
  { a: "/facturas", etiqueta: "Facturas" },
  { a: "/facturas-recurrentes", etiqueta: "Facturación periódica" },
  { a: "/cartas-porte", etiqueta: "Cartas de porte" },
  { a: "/gastos", etiqueta: "Gastos" },
  { a: "/solicitudes-compra", etiqueta: "Solicitudes de compra" },
  { a: "/pedidos-compra", etiqueta: "Pedidos de compra" },
  { a: "/aprovisionamiento", etiqueta: "Aprovisionamiento" },
  { a: "/recepcion", etiqueta: "Buzón de facturas" },
  { a: "/cobros", etiqueta: "Cobros" },
  { a: "/pagos", etiqueta: "Pagos" },
  { a: "/cuentas-bancarias", etiqueta: "Cuentas bancarias" },
  { a: "/remesas", etiqueta: "Remesas" },
  { a: "/conciliacion", etiqueta: "Conciliación" },
  { a: "/prevision-tesoreria", etiqueta: "Previsión de tesorería" },
  { a: "/financiacion", etiqueta: "Financiación" },
  { a: "/almacenes", etiqueta: "Almacenes" },
  { a: "/stock", etiqueta: "Stock" },
  { a: "/recuentos", etiqueta: "Recuentos" },
  { a: "/caducidades", etiqueta: "Caducidades" },
  { a: "/agro", etiqueta: "Agro" },
  { a: "/produccion", etiqueta: "Producción" },
  { a: "/proyectos", etiqueta: "Proyectos" },
  { a: "/personal", etiqueta: "Personal" },
  { a: "/aprobaciones", etiqueta: "Aprobaciones" },
  { a: "/inmovilizado", etiqueta: "Inmovilizado" },
  { a: "/contabilidad", etiqueta: "Contabilidad" },
  { a: "/analisis", etiqueta: "Análisis por centro" },
  { a: "/objetivos-venta", etiqueta: "Objetivos de venta" },
  { a: "/consolidacion", etiqueta: "Consolidación de grupo" },
  { a: "/informes", etiqueta: "Informes" },
  { a: "/avisos", etiqueta: "Avisos" },
  { a: "/tipos-iva", etiqueta: "Tipos de IVA" },
  { a: "/empresa", etiqueta: "Empresa" },
  { a: "/parametros", etiqueta: "Parámetros" },
  { a: "/modulos", etiqueta: "Módulos" },
  { a: "/personalizacion", etiqueta: "Campos personalizados" },
  { a: "/integraciones", etiqueta: "Integraciones" },
  { a: "/auditoria", etiqueta: "Auditoría" },
  { a: "/implantacion", etiqueta: "Implantación" },
];

function alternarTema() {
  const raiz = document.documentElement;
  const oscuro = raiz.getAttribute("data-theme") === "dark";
  if (oscuro) raiz.removeAttribute("data-theme");
  else raiz.setAttribute("data-theme", "dark");
  try {
    localStorage.setItem("tema", oscuro ? "light" : "dark");
  } catch {
    /* ignore */
  }
}

export function Shell() {
  const { usuario, empresa, salir } = useAuth();
  const [abierto, setAbierto] = useState(false);
  const esMovil = () => typeof window !== "undefined" && window.innerWidth <= 860;
  const cerrarEnMovil = () => { if (esMovil()) setAbierto(false); };

  return (
    <div className={`shell${abierto ? " abierta" : ""}`}>
      <aside className={`shell-aside${abierto ? " abierta" : ""}`}>
        <div style={{ display: "flex", alignItems: "center", gap: 10, padding: "4px 8px 18px", cursor: "pointer" }} onClick={() => setAbierto((v) => !v)}>
          <div style={{ width: 34, height: 34, borderRadius: 10, background: "linear-gradient(120deg, var(--brand1), var(--brand2))", display: "grid", placeItems: "center", color: "#fff", fontWeight: 800, flex: "none" }}>A</div>
          {abierto && <strong style={{ color: "var(--navy)" }}>Core Evolution</strong>}
        </div>
        <nav style={{ display: "flex", flexDirection: "column", gap: 4 }}>
          {NAV.map((n) => (
            <NavLink
              key={n.a}
              to={n.a}
              onClick={cerrarEnMovil}
              style={({ isActive }) => ({
                display: "flex",
                alignItems: "center",
                gap: 10,
                padding: "10px 12px",
                borderRadius: 10,
                fontWeight: 600,
                color: isActive ? "var(--accent)" : "var(--muted)",
                background: isActive ? "var(--accent-soft)" : "transparent",
                whiteSpace: "nowrap",
              })}
            >
              <span style={{ width: 8, height: 8, borderRadius: 999, background: "currentColor", flex: "none" }} />
              {abierto && n.etiqueta}
            </NavLink>
          ))}
        </nav>
        {abierto && (
          <a href="/" style={{ display: "block", marginTop: 18, padding: "10px 12px", fontSize: 12.5, color: "var(--muted)" }}>
            ← Interfaz clásica
          </a>
        )}
      </aside>

      <div className={`shell-backdrop${abierto ? " visible" : ""}`} onClick={() => setAbierto(false)} aria-hidden="true" />

      <div style={{ minWidth: 0 }}>
        <header className="shell-header" style={{ height: 64, borderBottom: "1px solid var(--line)", background: "var(--surface)", display: "flex", alignItems: "center", justifyContent: "space-between", padding: "0 24px", position: "sticky", top: 0, zIndex: 20, gap: 10 }}>
          <div style={{ display: "flex", alignItems: "center", gap: 10, minWidth: 0 }}>
            <button className="btn small secondary shell-burger" onClick={() => setAbierto((v) => !v)} aria-label="Menú">☰</button>
            <span className="pill shell-preview" title="Vista previa de la nueva interfaz">Nueva interfaz · vista previa</span>
            <span className="pill" style={{ overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap", maxWidth: "46vw" }}>{empresa?.razonSocial}</span>
          </div>
          <div style={{ display: "flex", alignItems: "center", gap: 10, flex: "none" }}>
            <button className="btn small secondary" onClick={alternarTema} aria-label="Cambiar tema">◐</button>
            <span className="muted shell-usuario" style={{ fontWeight: 600 }}>{usuario?.nombre}</span>
            <button className="btn small secondary" onClick={salir}>Salir</button>
          </div>
        </header>
        <main className="shell-main">
          <Outlet />
        </main>
      </div>
    </div>
  );
}

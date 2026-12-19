fn main() {
    println!("cargo:rerun-if-changed=app.ico");
    println!("cargo:rerun-if-changed=app.manifest");
    println!("cargo:rerun-if-changed=app.rc");
    println!("cargo:rerun-if-changed=web/index.html");
    println!("cargo:rerun-if-changed=web/overlay.css");
    println!("cargo:rerun-if-changed=web/overlay.js");
    println!("cargo:rerun-if-changed=web/vendor/peerjs.min.js");

    #[cfg(target_os = "windows")]
    {
        embed_resource::compile("app.rc", embed_resource::NONE)
            .manifest_required()
            .expect("failed to embed Windows resources (icon + manifest)");
    }
}

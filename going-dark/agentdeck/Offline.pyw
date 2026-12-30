import queue
import threading
import tkinter as tk
from session import Session

class Window:
    def __init__(self,root):
        self.root=root
        self.events=queue.Queue()
        self.session=None
        self.busy=False
        root.title("AgentDeck  |  Offline VM")
        root.geometry("720x510")
        root.minsize(560,410)
        bg="#17191f"
        root.configure(bg=bg,padx=26,pady=24)
        def label(text,size,color):
            item=tk.Label(root,text=text,fg=color,bg=bg,font=("Segoe UI",size),anchor="w")
            item.pack(fill="x",pady=3)
            return item
        self.toggle=tk.Button(root,text="Start offline VM",command=self.switch,bg="#a3e9ca",fg="#142b24",
                              relief="flat",padx=15,pady=7,font=("Segoe UI",11))
        self.toggle.pack(anchor="ne")
        label("Going Dark   /   Offline VM",19,"#e4e9f5")
        label("Debian   •   Qwen2.5 7B   •   No network, cloud or tools",11,"#aeb7cc")
        self.status=label("Start the guest to enable local chat.",11,"#a3e9ca")
        self.output=tk.Text(root,bg=bg,relief="flat",wrap="word",font=("Segoe UI",12),
                            fg="#e8e9f2",state="disabled",exportselection=False)
        self.output.pack(fill="both",expand=True,pady=12)
        label("One question at a time. No saved history. Windows can still see your input.",10,"#aeb7cc")
        self.send=tk.Button(root,text="Send locally",command=self.submit,state="disabled",
                            bg="#303749",fg="white",relief="flat",padx=14,pady=9)
        self.send.pack(side="right",padx=(10,0))
        self.entry=tk.Entry(root,bg="#262b37",fg="white",insertbackground="white",font=("Segoe UI",12),
                            relief="flat",state="disabled",exportselection=False)
        self.entry.pack(side="left",fill="x",expand=True,ipady=7)
        self.entry.bind("<Return>",lambda e:self.submit())
        root.protocol("WM_DELETE_WINDOW",self.close)
        self.poll()

    def show(self,msg):
        self.output.configure(state="normal")
        self.output.delete("1.0","end")
        self.output.insert("end",msg)
        self.output.configure(state="disabled")

    def controls(self,on):
        for w in (self.send,self.entry):
            w.configure(state="normal" if on else "disabled")
        if on:
            self.entry.focus_set()

    def switch(self):
        if self.session:
            self.stop("Session ended.")
        else:
            self.session=Session()
            self.toggle.configure(text="End session")
            self.run(None)

    def stop(self,message):
        if self.session:
            self.session.close()
        self.session=None
        self.toggle.configure(text="Start offline VM")
        self.entry.configure(state="normal")
        self.entry.delete(0,"end")
        self.controls(False)
        self.show("")
        self.status.configure(text=message)

    def close(self):
        self.stop("")
        self.root.destroy()

    def submit(self):
        if self.session and self.session.ready and not self.busy:
            text=self.entry.get()
            if not text.strip() or len(text.encode())>2048 or "<|" in text:
                self.status.configure(text="Use up to 2,048 bytes without model control tokens.")
                return
            self.entry.delete(0,"end")
            self.run(text)

    def run(self,text):
        session=self.session
        self.busy=True
        self.controls(False)
        self.show("")
        self.status.configure(text="Checking isolation and testing the model…" if text is None else "Running locally…")
        def work():
            try:
                answer=session.start() if text is None else session.ask(text)
                self.events.put((session,answer,None))
            except RuntimeError as exc:
                self.events.put((session,None,str(exc)))
            except Exception:
                self.events.put((session,None,"Offline guest failed. Nothing forwarded."))
        threading.Thread(target=work,daemon=True).start()

    def poll(self):
        while not self.events.empty():
            session,answer,error=self.events.get_nowait()
            if session is not self.session:
                continue
            self.busy=False
            if error:
                self.stop(error)
            else:
                self.status.configure(text="Offline guest ready")
                self.controls(True)
                self.show(answer or "")
        if self.session and self.session.ready and self.session.proc.poll() is not None:
            self.stop("Guest disconnected.")
        self.root.after(120,self.poll)

if __name__=="__main__":
    win=tk.Tk()
    Window(win)
    win.mainloop()

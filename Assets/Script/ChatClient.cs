using System.Collections;
using System.Collections.Generic;

using System.Net.Sockets;

using System.Threading.Tasks;
using System.Threading;

using System;
using System.Linq;

using UnityEngine;
using UnityEngine.UI;

public class ChatClient : MonoBehaviour
{

	//UGUI
	public Button loginButton;
	public Button logoutButton;
	public Button sendButton;
	public InputField profile;

    public InputField input;

	public Text chatList;

    //定义套接字
	Socket socket;

	// 随机数，用于模拟丢包
	static System.Random rand = new System.Random(123);

	const double LOSS_RATE = 0.1;

	Task<int> receiveTask = null;

	//接收和发送缓冲区大小
	const int BUFF_LEN = 5; //模拟拆包问题，将缓冲区设置得小一些

	 ByteArray readBuff = new ByteArray(BUFF_LEN);
	 // 发送缓冲区队列
	Queue<ByteArray> writeQueue = new Queue<ByteArray>();
	static AutoResetEvent writeQueueReadyEvent = new AutoResetEvent(false);

	static AutoResetEvent respRecievedEvent = new AutoResetEvent(false);
    // 发送失败的重试次数
	const int MAX_RETRIES = 10;

	 // 缓冲区不够，处理拆包的参数
    int curBodyLen = 0;
    int curReadBodyLen = 0;
    string bodyString = "";
	string chatString = ""; // 用于显示的消息

	static bool simulateLoss(double lossRate) {
		if (rand.NextDouble() < lossRate) {
			Debug.Log("Drop packet");
			return false;
		}
		return true;
	}

	void Start() {
		sendButton.interactable = false;
		logoutButton.interactable = false;
        input.interactable = false;
		
	}

	void Update() {
		chatList.text = chatString;

		UIUpdate();
    }

	//解析带有长度的信息的消息
    void OnReceiveData() {

		if (readBuff.length == 0) {
			// 数据已经接收完毕
			return;
		}

		Debug.Log("[Recv 1] 缓冲区中数据长度=" + readBuff.length);
        Debug.Log("[Recv 2] 缓冲区内容=" + readBuff.debug());

		if (curReadBodyLen >= curBodyLen){
			
			if ( readBuff.length < 2) {
				//缓冲区中的数据的长度信息不完整，长度至少两个字节
				return;
			}

			//解析长度
			//利用小端的方式计算消息体的长度
			Int16 bodyLength =(short)((readBuff.bytes[readBuff.readIdx+1] << 8) | readBuff.bytes[readBuff.readIdx]);

			curBodyLen = bodyLength;
            curReadBodyLen = 0;
			readBuff.readIdx += 2;

		}

		// 从缓冲区中读取数据
		int curLeftBodyLen = curBodyLen - curReadBodyLen;
		int curReadLen = 0;
		if (readBuff.length >= curLeftBodyLen) {
			curReadLen = curLeftBodyLen;
		}
		else {
			curReadLen = readBuff.length;
		}

		byte[] body = new byte[curReadLen];
		//Array.Copy(readBuff.bytes, readBuff.readIdx + 2, body, 0, curReadLen);
		readBuff.read(body, 0, curReadLen);

		bodyString += System.Text.Encoding.UTF8.GetString(body);
		curReadBodyLen += curReadLen;

		if (curBodyLen == curReadBodyLen) {
			Debug.Log("[Recv 4] body=" + bodyString);
            //socket.LocalEndPoint.ToString()
            if (bodyString.Contains(socket.LocalEndPoint.ToString())) {
				ByteArray ba = writeQueue.First();
				string sendStr = System.Text.Encoding.UTF8.GetString(ba.bytes, ba.readIdx + 2, ba.length - 2);

				if (sendStr == bodyString) {
					respRecievedEvent.Set();
				}	
			}

			//消息处理
			if (chatString.Length > 0) {
				chatString = chatString + "\n" + bodyString;
			}
			else {
				chatString = bodyString;
			}
			bodyString = "";
		}

		Debug.Log("[Recv 5] 更新后的缓冲区内容=" + readBuff.debug());

		OnReceiveData();
	}

	async void OnReceive() {
		while (true) {
			int received = await socket
								.ReceiveAsync(new System.ArraySegment<byte>(readBuff.bytes, readBuff.writeIdx, readBuff.remain), 
								SocketFlags.None);
			
			if (received == 0) {
				continue;
			}

			Debug.Log("Recived " + received);
			readBuff.writeIdx += received;
			OnReceiveData();
		}
	}


    async void OnSend() {
        int retryCount = 0;

        // 建立连接后，在后台持续的发送数据和接收数据
        while (true) {
            ByteArray ba = null;

			if (writeQueue.Count == 0) {
				await Task.Run(() =>  
				{  
					writeQueueReadyEvent.WaitOne(); // 这将阻塞后台线程，但不会阻塞当前 async 方法的调用线程  
				});  
			}

			ba = writeQueue.First();

			Debug.Log(ba.debug());

			if (ba != null) {
				int sent = 0;

				if (simulateLoss(LOSS_RATE)) {
					while (sent < ba.length)
					sent += await socket
									.SendAsync(new System.ArraySegment<byte>(ba.bytes, ba.readIdx + sent, ba.length - sent ), 
									SocketFlags.None);
				}

				bool isReceived = false;

				await Task.Run(() =>  
				{  
					isReceived = respRecievedEvent.WaitOne(11000);   
				});

				if (isReceived) {
					retryCount = 0;
					lock(writeQueue) {
						writeQueue.Dequeue();
					}
				}
				else {
					++retryCount;

				}

				if (retryCount > MAX_RETRIES) {
					break;
				}
				
			}    
		}
    }

    //点击连接按钮
	public async void Login()
	{
		if (profile.text == "") {
			Debug.Log("Please enter the profile.");
			return;
		}

		loginButton.interactable = false;
        profile.interactable = false;
		//Connect
		socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
		try {
			await socket.ConnectAsync("127.0.0.1", 8888);

			Debug.Log("Connected");

			sendButton.interactable = true;
			logoutButton.interactable = true;
            input.interactable = true;

			OnSend();
			OnReceive();
		}
		catch (System.Exception e) {
			Debug.Log(e.Message);
			loginButton.interactable = true;
		}
		
		
		
	}

    //点击发送按钮
	public async void Send()
	{
		//sendButton.interactable = false;

		 // 发送数据之前带上发送数据的长度
		string sendStr = profile.text + "(" + socket.LocalEndPoint.ToString() + ") : " + input.text;
		//string sendStr = profile.text + "(192.168.160.55) : " + input.text;
		byte[] bodyBytes = System.Text.Encoding.Default.GetBytes(sendStr);

		// 发送数据的长度：两个字节
		Int16 len = (Int16)bodyBytes.Length;
		byte[] lenBytes = BitConverter.GetBytes(len);

		if (!BitConverter.IsLittleEndian) {
			//将大端编码修改为小端
			lenBytes.Reverse();
		}

		// 将发送数据长度和发送数据拼接在一起
		byte[] sendBytes = lenBytes.Concat(bodyBytes).ToArray();
        ByteArray ba = new ByteArray(sendBytes);

		//写入发送缓冲区
		lock(writeQueue) {
			writeQueue.Enqueue(ba);
		}

		Debug.Log("Send " + sendStr);

		if(writeQueue.Count == 1) {
			// 发送队列中有数据
			writeQueueReadyEvent.Set();  
		}
		
		//sendButton.interactable = true;
	}

	//点击断开按钮
	public void Logout()
	{
		// disconnButton.interactable = false;
		sendButton.interactable = false;

		// netStream.Close();
		// tcpClient.Close();
		socket.Shutdown(SocketShutdown.Both);

		logoutButton.interactable = false;
		loginButton.interactable = true;
        profile.interactable = true;
        socket.Close();
		
	}

	public void UIUpdate() 
	{
        if (profile.interactable)
        {
            if (profile != null && profile.text.Length > 0)
            {
                loginButton.interactable = true;
            }
            else { loginButton.interactable = false; }
        }
        else { loginButton.interactable = false; }

        if (input != null && input.text.Length > 0 && Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Send();
        }
    }
}

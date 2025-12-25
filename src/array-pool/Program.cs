// See https://aka.ms/new-console-template for more information
using System.Buffers;

Console.WriteLine("Hello, Array-Pool !");

// Pooling in generally is for performance optimization to reduce allocations and garbage collection overhead.

// Pooling can be simple object pooling or more complex resource pooling based on the application's needs.

ArrayPool<int>.Shared.Rent(10); // Rent an array of at least 10 integers from the shared pool